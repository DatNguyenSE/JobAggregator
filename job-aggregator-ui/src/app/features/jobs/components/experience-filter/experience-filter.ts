import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';

export interface FilterOption {
  value: string;
  label: string;
}

/** Multi-select chip group. Nothing is selected by default, which means "no filter". */
@Component({
  selector: 'app-experience-filter',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './experience-filter.html',
  styleUrl: './experience-filter.scss',
})
export class ExperienceFilterComponent {
  readonly label = input.required<string>();
  readonly options = input.required<readonly FilterOption[]>();
  readonly selected = model<string[]>([]);

  isSelected(value: string): boolean {
    return this.selected().includes(value);
  }

  toggle(value: string): void {
    const current = this.selected();
    this.selected.set(
      current.includes(value) ? current.filter((v) => v !== value) : [...current, value],
    );
  }
}
