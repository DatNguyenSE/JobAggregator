import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { foldText } from '../../../../shared/utils/text';

/**
 * Multi-select for occupation labels. Chosen labels show as removable tags. Typing narrows the list (accents
 * and capitals do not matter), Enter or a click adds one, Backspace on an empty box removes the last tag.
 */
@Component({
  selector: 'app-occupation-picker',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:click)': 'closeOnOutsideClick($event)' },
  template: `
    <div class="picker" [class.invalid]="invalid()">
      <div class="box" (click)="focusInput()">
        @for (label of selected(); track label) {
          <span class="tag">
            {{ label }}
            <button
              type="button"
              class="tag-x"
              [attr.aria-label]="'Bỏ ngành ' + label"
              (click)="remove(label); $event.stopPropagation()"
            >
              <app-icon name="x" [size]="12" />
            </button>
          </span>
        }
        <input
          #field
          class="tag-input"
          type="text"
          role="combobox"
          autocomplete="off"
          aria-label="Tìm ngành nghề"
          [attr.aria-expanded]="open() && !atMax()"
          [placeholder]="placeholder()"
          [value]="query()"
          [disabled]="atMax()"
          (input)="onInput($event)"
          (focus)="open.set(true)"
          (keydown)="onKey($event)"
        />
      </div>
      @if (open() && !atMax()) {
        <ul class="options" role="listbox" aria-label="Ngành nghề">
          @for (option of matches(); track option; let i = $index) {
            <li>
              <button
                type="button"
                role="option"
                [class.active]="i === active()"
                [attr.aria-selected]="false"
                (mousedown)="$event.preventDefault()"
                (click)="add(option)"
              >
                {{ option }}
              </button>
            </li>
          } @empty {
            <li class="empty">Không có ngành nào khớp</li>
          }
        </ul>
      }
    </div>
    <p class="count">Đã chọn {{ selected().length }}/{{ max() }}</p>
  `,
  styleUrl: './occupation-picker.scss',
})
export class OccupationPickerComponent {
  /** Every label that can be chosen. */
  readonly options = input.required<readonly string[]>();
  readonly selected = model<string[]>([]);
  readonly max = input(10);
  readonly placeholder = input('Gõ để tìm, ví dụ: IT, bán hàng, nhà hàng');
  readonly invalid = input(false);

  protected readonly query = signal('');
  protected readonly open = signal(false);
  protected readonly active = signal(0);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly atMax = computed(() => this.selected().length >= this.max());

  protected readonly matches = computed(() => {
    const chosen = new Set(this.selected());
    const needle = foldText(this.query());
    return this.options()
      .filter((label) => !chosen.has(label) && (!needle || foldText(label).includes(needle)))
      .slice(0, 60);
  });

  protected add(label: string): void {
    if (this.atMax() || this.selected().includes(label)) return;
    this.selected.update((list) => [...list, label]);
    this.query.set('');
    this.active.set(0);
  }

  protected remove(label: string): void {
    this.selected.update((list) => list.filter((item) => item !== label));
  }

  protected onInput(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
    this.active.set(0);
    this.open.set(true);
  }

  protected onKey(event: KeyboardEvent): void {
    const count = this.matches().length;
    if (event.key === 'ArrowDown' && count) {
      event.preventDefault();
      this.open.set(true);
      this.active.set((this.active() + 1) % count);
    } else if (event.key === 'ArrowUp' && count) {
      event.preventDefault();
      this.active.set((this.active() - 1 + count) % count);
    } else if (event.key === 'Enter') {
      // Enter must not submit the profile form.
      event.preventDefault();
      const option = this.matches()[this.active()];
      if (option) this.add(option);
    } else if (event.key === 'Backspace' && !this.query() && this.selected().length) {
      this.selected.update((list) => list.slice(0, -1));
    } else if (event.key === 'Escape') {
      this.open.set(false);
    }
  }

  protected focusInput(): void {
    this.host.nativeElement.querySelector<HTMLInputElement>('.tag-input')?.focus();
  }

  protected closeOnOutsideClick(event: Event): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node))
      this.open.set(false);
  }
}
