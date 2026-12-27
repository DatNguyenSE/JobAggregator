import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  model,
  signal,
  viewChild,
} from '@angular/core';
import { foldText } from '../../utils/text';
import { FilterPopoverComponent } from '../filter-popover/filter-popover';

export interface SelectOption {
  value: string;
  label: string;
  /** Number of jobs behind this option, shown on the right. */
  count?: number;
}

/**
 * Single-choice filter. Opens a list with an optional search box; picking a row applies it and
 * closes the list.
 */
@Component({
  selector: 'app-select-filter',
  imports: [FilterPopoverComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-filter-popover
      [label]="label()"
      [summary]="summary()"
      [clearable]="clearable() && !!allLabel()"
      (cleared)="pick(null)"
    >
      @if (searchable()) {
        <input
          class="search"
          type="search"
          placeholder="Tìm..."
          autocomplete="off"
          [attr.aria-label]="'Tìm ' + label().toLowerCase()"
          [value]="query()"
          (input)="query.set($any($event.target).value)"
        />
      }
      <ul class="list" role="listbox" [attr.aria-label]="label()">
        @if (allLabel()) {
          <li>
            <button
              type="button"
              role="option"
              [attr.aria-selected]="selected() === null"
              [class.selected]="selected() === null"
              (click)="pick(null)"
            >
              <span class="text">{{ allLabel() }}</span>
            </button>
          </li>
        }
        @for (option of visible(); track option.value) {
          <li>
            <button
              type="button"
              role="option"
              [attr.aria-selected]="selected() === option.value"
              [class.selected]="selected() === option.value"
              (click)="pick(option.value)"
            >
              <span class="text">{{ option.label }}</span>
              @if (option.count !== undefined) {
                <span class="count">{{ option.count }}</span>
              }
            </button>
          </li>
        } @empty {
          <li class="empty">Không có kết quả</li>
        }
      </ul>
    </app-filter-popover>
  `,
  styleUrl: './select-filter.scss',
})
export class SelectFilterComponent {
  readonly label = input.required<string>();
  readonly options = input.required<readonly SelectOption[]>();
  /** Text of the "no filter" row. Leave empty when one value must always be chosen. */
  readonly allLabel = input('');
  readonly searchable = input(false);
  /** Show an × on the pill that goes back to "all". Needs `allLabel`, since "all" must be a choice. */
  readonly clearable = input(false);
  /** Value of the chosen option; null means "all". */
  readonly selected = model<string | null>(null);

  protected readonly query = signal('');
  private readonly popover = viewChild(FilterPopoverComponent);

  protected readonly summary = computed(() => {
    const value = this.selected();
    if (value === null) return null;
    return this.options().find((option) => option.value === value)?.label ?? null;
  });

  protected readonly visible = computed(() => {
    const needle = foldText(this.query());
    if (!needle) return this.options();
    return this.options().filter((option) => foldText(option.label).includes(needle));
  });

  protected pick(value: string | null): void {
    this.selected.set(value);
    this.query.set('');
    this.popover()?.close(true);
  }
}
