import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { FilterPopoverComponent } from '../filter-popover/filter-popover';

export interface RangeOption {
  value: string;
  label: string;
}

/**
 * The selection after the user clicks one level of an ordered scale.
 * Nothing selected: pick that level. A level outside the current range extends the range to it.
 * A level inside the range starts over from that level, and clicking the only chosen level clears it.
 */
export function nextRange(
  order: readonly string[],
  selected: readonly string[],
  clicked: string,
): string[] {
  const index = order.indexOf(clicked);
  if (index < 0) return [...selected];
  const picked = selected.map((value) => order.indexOf(value)).filter((n) => n >= 0);
  if (!picked.length) return [clicked];
  const low = Math.min(...picked);
  const high = Math.max(...picked);
  if (low === high && low === index) return [];
  if (index < low) return order.slice(index, high + 1);
  if (index > high) return order.slice(low, index + 1);
  return [clicked];
}

/** "Junior – Senior", or just "Junior" for one level. Null when nothing is selected. */
export function describeRange(
  options: readonly RangeOption[],
  selected: readonly string[],
): string | null {
  const picked = options.filter((option) => selected.includes(option.value));
  if (!picked.length) return null;
  const first = picked[0].label;
  const last = picked[picked.length - 1].label;
  return first === last ? first : `${first} – ${last}`;
}

/**
 * Filter over an ordered scale (years of experience, seniority). The user picks a start and an
 * end level; the selection is every level between them. Nothing selected means "no filter".
 */
@Component({
  selector: 'app-range-filter',
  imports: [FilterPopoverComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-filter-popover
      [label]="label()"
      [summary]="summary()"
      [clearable]="clearable()"
      (cleared)="selected.set([])"
    >
      <ol class="steps" [attr.aria-label]="label()">
        @for (option of options(); track option.value; let i = $index) {
          <li [class.linked]="isLinked(i)">
            <button
              type="button"
              class="step"
              [class.in-range]="isInRange(i)"
              [attr.aria-pressed]="isInRange(i)"
              (click)="pick(option.value)"
            >
              <span class="dot" aria-hidden="true"></span>
              <span class="text">{{ option.label }}</span>
            </button>
          </li>
        }
      </ol>
      <footer class="foot">
        <span class="hint">Bấm hai mức để chọn một khoảng</span>
        @if (summary()) {
          <button type="button" class="reset" (click)="selected.set([])">Xóa</button>
        }
      </footer>
    </app-filter-popover>
  `,
  styleUrl: './range-filter.scss',
})
export class RangeFilterComponent {
  readonly label = input.required<string>();
  /** The scale from lowest to highest. */
  readonly options = input.required<readonly RangeOption[]>();
  /** Every level in the chosen range. */
  readonly selected = model<string[]>([]);
  /** Show an × on the pill that clears the range. */
  readonly clearable = input(false);
  /** Pill text for the chosen range, when the scale has a shorter way to say it (null = nothing chosen). */
  readonly summaryText = input<string | null | undefined>(undefined);

  protected readonly summary = computed(() => {
    const text = this.summaryText();
    return text !== undefined ? text : describeRange(this.options(), this.selected());
  });

  private readonly bounds = computed(() => {
    const indexes = this.options()
      .map((option, i) => (this.selected().includes(option.value) ? i : -1))
      .filter((i) => i >= 0);
    return indexes.length ? { low: Math.min(...indexes), high: Math.max(...indexes) } : null;
  });

  protected isInRange(i: number): boolean {
    const range = this.bounds();
    return !!range && i >= range.low && i <= range.high;
  }

  /** The line below step i is filled when the range continues to the next step. */
  protected isLinked(i: number): boolean {
    const range = this.bounds();
    return !!range && i >= range.low && i < range.high;
  }

  protected pick(value: string): void {
    this.selected.set(
      nextRange(
        this.options().map((option) => option.value),
        this.selected(),
        value,
      ),
    );
  }
}
