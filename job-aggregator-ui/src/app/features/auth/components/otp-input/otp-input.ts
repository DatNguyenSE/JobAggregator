import {
  Component,
  ElementRef,
  forwardRef,
  Input,
  OnInit,
  QueryList,
  ViewChildren,
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

@Component({
  selector: 'app-otp-input',
  standalone: true,
  imports: [],
  templateUrl: './otp-input.html',
  styleUrl: './otp-input.scss',
  providers: [
    {
      provide: NG_VALUE_ACCESSOR,
      useExisting: forwardRef(() => OtpInputComponent),
      multi: true,
    },
  ],
})
export class OtpInputComponent implements ControlValueAccessor, OnInit {
  @Input() length = 6;
  @Input() disabled = false;

  digits: string[] = Array(6).fill('');

  @ViewChildren('digitInput') inputs!: QueryList<ElementRef<HTMLInputElement>>;

  onChange: (value: string) => void = () => {};
  onTouched: () => void = () => {};

  ngOnInit() {
    this.digits = Array(this.length).fill('');
  }

  writeValue(value: unknown): void {
    const valStr = typeof value === 'string' || typeof value === 'number' ? String(value) : '';
    this.digits = Array(this.length).fill('');
    for (let i = 0; i < Math.min(this.length, valStr.length); i++) {
      this.digits[i] = valStr[i];
    }
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.disabled = isDisabled;
  }

  onInput(event: Event, index: number): void {
    const input = event.target as HTMLInputElement;
    let val = input.value.replace(/[^0-9]/g, '');

    if (val.length > 1) {
      val = val.slice(0, this.length - index);
      for (let i = 0; i < val.length; i++) {
        this.digits[index + i] = val[i];
      }
      this.notifyChange();
      const nextIndex = Math.min(this.length - 1, index + val.length);
      this.focusInput(nextIndex);
      return;
    }

    this.digits[index] = val;
    this.notifyChange();

    if (val && index < this.length - 1) {
      this.focusInput(index + 1);
    }
  }

  onKeyDown(event: KeyboardEvent, index: number): void {
    if (event.key === 'Backspace') {
      if (!this.digits[index] && index > 0) {
        this.digits[index - 1] = '';
        this.notifyChange();
        this.focusInput(index - 1);
      }
    } else if (event.key === 'ArrowLeft' && index > 0) {
      this.focusInput(index - 1);
      event.preventDefault();
    } else if (event.key === 'ArrowRight' && index < this.length - 1) {
      this.focusInput(index + 1);
      event.preventDefault();
    }
  }

  onPaste(event: ClipboardEvent): void {
    event.preventDefault();
    const pastedData = event.clipboardData?.getData('text') || '';
    const val = pastedData.replace(/[^0-9]/g, '').slice(0, this.length);

    if (val) {
      this.digits = Array(this.length).fill('');
      for (let i = 0; i < val.length; i++) {
        this.digits[i] = val[i];
      }
      this.notifyChange();
      const nextIndex = Math.min(this.length - 1, val.length);
      this.focusInput(nextIndex);
    }
  }

  trackByFn(index: number): number {
    return index;
  }

  private notifyChange(): void {
    const code = this.digits.join('');
    this.onChange(code);
    this.onTouched();
  }

  private focusInput(index: number): void {
    const inputArr = this.inputs.toArray();
    if (inputArr[index]) {
      inputArr[index].nativeElement.focus();
      // Optionally select the text
      setTimeout(() => inputArr[index].nativeElement.select(), 10);
    }
  }
}
