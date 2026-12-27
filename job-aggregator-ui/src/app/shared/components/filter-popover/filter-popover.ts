import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  inject,
  input,
  signal,
  viewChild,
  computed,
  output,
} from '@angular/core';
import { IconComponent, IconName } from '../icon/icon';

/**
 * A filter pill that opens a panel under itself (desktop) or a bottom sheet (phones).
 * The pill shows the label, or the current choice once `summary` is set (the label stays in the
 * accessible name). Panel content is projected, so each filter brings its own controls.
 * A `clearable` pill swaps its chevron for an × that emits `cleared`.
 */
@Component({
  selector: 'app-filter-popover',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:click)': 'onDocumentClick($event)',
    '(document:keydown.escape)': 'close(true)',
    '(window:resize)': 'close(false)',
  },
  template: `
    <button
      #trigger
      type="button"
      class="trigger"
      [class.active]="!!summary()"
      [class.open]="open()"
      [class.accent]="accent()"
      [class.clearable]="showClear()"
      aria-haspopup="dialog"
      [attr.aria-expanded]="open()"
      [attr.title]="summary() ? label() + ': ' + summary() : null"
      (click)="toggle()"
    >
      @if (icon(); as name) {
        <app-icon class="icon" [name]="name" [size]="15" />
      }
      @if (summary(); as text) {
        <span class="visually-hidden">{{ label() }}: </span>
        <span class="summary">{{ text }}</span>
      } @else {
        <span class="name">{{ label() }}</span>
      }
      @if (!showClear()) {
        <svg class="chevron" viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
          <path d="m4 6 4 4 4-4" />
        </svg>
      }
    </button>
    @if (showClear()) {
      <button type="button" class="clear" [attr.aria-label]="'Bỏ lọc ' + label()" (click)="clear()">
        <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
          <path d="m4.5 4.5 7 7m0-7-7 7" />
        </svg>
      </button>
    }
    @if (open()) {
      <div class="backdrop" (click)="close(true)"></div>
      <div #panel class="panel" role="dialog" tabindex="-1" [attr.aria-label]="label()">
        <header class="sheet-head">
          <strong>{{ label() }}</strong>
          <button
            type="button"
            class="done"
            [class.plain]="sheetAction() === 'close'"
            (click)="close(true)"
          >
            {{ sheetAction() === 'close' ? 'Đóng' : 'Xong' }}
          </button>
        </header>
        <div class="body"><ng-content /></div>
      </div>
    }
  `,
  styleUrl: './filter-popover.scss',
})
export class FilterPopoverComponent {
  /** Name of the filter, shown on the pill and as the panel title. */
  readonly label = input.required<string>();
  /** Current choice in words. Empty or null means the filter is off. */
  readonly summary = input<string | null>(null);
  /** Optional icon before the text. */
  readonly icon = input<IconName | null>(null);
  /** Brand-coloured pill, for the one filter that should stand apart from the rest. */
  readonly accent = input(false);
  /** While a choice is set, show an × that clears it (the parent does the clearing on `cleared`). */
  readonly clearable = input(false);
  readonly cleared = output<void>();
  /**
   * The phone sheet's header button. "done" (Xong) suits panels whose choices apply at once; a panel
   * with its own apply button uses "close" (Đóng), so closing does not read as applying.
   */
  readonly sheetAction = input<'done' | 'close'>('done');

  protected readonly open = signal(false);
  protected readonly showClear = computed(() => this.clearable() && !!this.summary());

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  private readonly panel = viewChild<ElementRef<HTMLElement>>('panel');

  private readonly onScroll = (event: Event): void => {
    // Scrolling inside the panel (a long list) must not close it.
    if (!this.panel()?.nativeElement.contains(event.target as Node)) this.close(false);
  };

  constructor() {
    this.destroyRef.onDestroy(() => window.removeEventListener('scroll', this.onScroll, true));
  }

  protected toggle(): void {
    if (this.open()) {
      this.close(false);
      return;
    }
    this.open.set(true);
    // Once the panel exists: place it against the pill (fixed, so no parent can clip it) and
    // move focus into it.
    afterNextRender(
      () => {
        const panel = this.panel()?.nativeElement;
        const trigger = this.trigger()?.nativeElement;
        if (!panel || !trigger) return;
        const pill = trigger.getBoundingClientRect();
        const left = Math.max(8, Math.min(pill.left, window.innerWidth - panel.offsetWidth - 8));
        const below = pill.bottom + 8;
        const fitsBelow = below + panel.offsetHeight <= window.innerHeight - 8;
        const top = fitsBelow ? below : Math.max(8, pill.top - 8 - panel.offsetHeight);
        panel.style.setProperty('--pop-top', `${top}px`);
        panel.style.setProperty('--pop-left', `${left}px`);
        // An ancestor with transform/filter/contain turns `fixed` into "relative to that ancestor",
        // so measure where the panel really landed and shift it by the difference.
        const landed = panel.getBoundingClientRect();
        const dx = left - landed.left;
        const dy = top - landed.top;
        if (Math.abs(dx) > 0.5 || Math.abs(dy) > 0.5) {
          panel.style.setProperty('--pop-top', `${top + dy}px`);
          panel.style.setProperty('--pop-left', `${left + dx}px`);
        }
        panel.classList.add('placed');
        window.addEventListener('scroll', this.onScroll, true);
        const field = panel.querySelector<HTMLElement>('input, button:not(.done)');
        (field ?? panel).focus({ preventScroll: true });
      },
      { injector: this.injector },
    );
  }

  /** The × is about to disappear with the choice it clears, so focus moves to the pill. */
  protected clear(): void {
    this.close(false);
    this.cleared.emit();
    this.trigger()?.nativeElement.focus();
  }

  /** Closes the panel; `restoreFocus` hands keyboard focus back to the pill. */
  close(restoreFocus: boolean): void {
    if (!this.open()) return;
    this.open.set(false);
    window.removeEventListener('scroll', this.onScroll, true);
    if (restoreFocus) this.trigger()?.nativeElement.focus();
  }

  protected onDocumentClick(event: Event): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.close(false);
  }
}
