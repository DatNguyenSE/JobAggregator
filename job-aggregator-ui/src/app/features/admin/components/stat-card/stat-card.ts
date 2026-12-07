import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';

export type StatTone = 'neutral' | 'success' | 'warning' | 'danger';

/** One KPI tile for the admin overview. Presentational: values come from the page. */
@Component({
  selector: 'app-stat-card',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <article class="stat" [attr.data-tone]="tone()">
      <span class="icon"><app-icon [name]="icon()" [size]="20" /></span>
      <div class="body">
        <p class="label">{{ label() }}</p>
        <strong class="value">{{ value() }}</strong>
        @if (hint()) {
          <small class="hint">{{ hint() }}</small>
        }
      </div>
    </article>
  `,
  styles: `
    :host {
      display: block;
    }
    .stat {
      display: flex;
      align-items: flex-start;
      gap: 14px;
      height: 100%;
      box-sizing: border-box;
      padding: 18px;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-md);
      background: var(--surface-color);
      box-shadow: var(--shadow-sm);
    }
    .icon {
      display: grid;
      place-items: center;
      width: 42px;
      height: 42px;
      flex: none;
      border-radius: var(--radius-sm);
      background: var(--sage);
      color: var(--sage-ink);
    }
    [data-tone='success'] .icon {
      background: var(--success-bg);
      color: var(--success-text);
    }
    [data-tone='warning'] .icon {
      background: var(--warning-bg);
      color: var(--warning-text);
    }
    [data-tone='danger'] .icon {
      background: var(--danger-bg);
      color: var(--danger-text);
    }
    .body {
      display: flex;
      flex-direction: column;
      min-width: 0;
    }
    .label {
      margin: 0;
      color: var(--text-muted);
      font-size: 0.84rem;
      font-weight: 500;
    }
    .value {
      margin: 2px 0;
      font-size: 1.75rem;
      line-height: 1.2;
      letter-spacing: -0.02em;
      font-variant-numeric: tabular-nums;
    }
    .hint {
      color: var(--text-faint);
      font-size: 0.78rem;
    }
  `,
})
export class StatCardComponent {
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
  readonly icon = input.required<IconName>();
  readonly hint = input('');
  readonly tone = input<StatTone>('neutral');
}
