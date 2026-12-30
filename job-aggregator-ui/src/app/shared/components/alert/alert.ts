import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { IconComponent, IconName } from '../icon/icon';

export type AlertTone = 'error' | 'warning' | 'success' | 'info';

const TONE_ICON: Record<AlertTone, IconName> = {
  error: 'xCircle',
  warning: 'alert',
  success: 'checkCircle',
  info: 'info',
};

/**
 * Inline message next to the thing it is about: a failed save, a saved form, a warning before an action.
 * The message goes in the content; actions can follow it in the same content.
 *
 *   <app-alert tone="error" heading="Chưa lưu được hồ sơ">{{ error }}</app-alert>
 */
@Component({
  selector: 'app-alert',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class]': "'app-alert tone-' + tone()",
    '[attr.role]': "tone() === 'error' || tone() === 'warning' ? 'alert' : 'status'",
  },
  template: `
    <app-icon class="al-icon" [name]="resolvedIcon()" [size]="20" />
    <div class="al-body">
      @if (heading()) {
        <strong class="al-heading">{{ heading() }}</strong>
      }
      <div class="al-text"><ng-content /></div>
    </div>
    @if (dismissible()) {
      <button type="button" class="al-close" aria-label="Đóng thông báo" (click)="dismissed.emit()">
        <app-icon name="x" [size]="16" />
      </button>
    }
  `,
  styles: `
    :host {
      --al-accent: var(--primary-color);
      --al-bg: var(--primary-light);
      --al-border: var(--primary-soft);
      --al-text: var(--text-main);

      display: flex;
      align-items: flex-start;
      gap: 12px;
      box-sizing: border-box;
      padding: 12px 14px;
      border: 1px solid var(--al-border);
      border-left: 4px solid var(--al-accent);
      border-radius: var(--radius-sm);
      background: var(--al-bg);
      color: var(--al-text);
      font-size: 0.9rem;
      line-height: 1.5;
      animation: al-in 0.2s ease-out both;
    }
    :host(.tone-error) {
      --al-accent: var(--danger-color);
      --al-bg: var(--danger-bg);
      --al-border: color-mix(in srgb, var(--danger-color) 28%, transparent);
      --al-text: var(--danger-text);
    }
    :host(.tone-warning) {
      --al-accent: var(--warning-color);
      --al-bg: var(--warning-bg);
      --al-border: var(--warning-border);
      --al-text: var(--warning-text);
    }
    :host(.tone-success) {
      --al-accent: var(--success-color);
      --al-bg: var(--success-bg);
      --al-border: var(--success-border);
      --al-text: var(--success-text);
    }
    .al-icon {
      margin-top: 1px;
      color: var(--al-accent);
    }
    .al-body {
      display: flex;
      flex: 1;
      flex-direction: column;
      gap: 2px;
      min-width: 0;
    }
    .al-heading {
      font-weight: 700;
    }
    .al-text {
      overflow-wrap: anywhere;
    }
    .al-text:empty {
      display: none;
    }
    .al-close {
      flex: none;
      margin: -4px -6px -4px 0;
      padding: 6px;
      border-radius: 6px;
      background: transparent;
      color: inherit;
      opacity: 0.7;
    }
    .al-close:hover:not(:disabled) {
      background: color-mix(in srgb, currentColor 10%, transparent);
      opacity: 1;
    }
    @keyframes al-in {
      from {
        opacity: 0;
        transform: translateY(-4px);
      }
    }
  `,
})
export class AlertComponent {
  readonly tone = input<AlertTone>('info');
  readonly heading = input('');
  readonly icon = input<IconName | null>(null);
  readonly dismissible = input(false);
  readonly dismissed = output<void>();
  protected readonly resolvedIcon = computed(() => this.icon() ?? TONE_ICON[this.tone()]);
}
