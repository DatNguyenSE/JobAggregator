import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ToastService, ToastTone } from '../../core/ui/toast.service';
import { IconComponent, IconName } from '../../shared/components/icon/icon';

const ICON: Record<ToastTone, IconName> = {
  success: 'checkCircle',
  error: 'xCircle',
  info: 'info',
  warning: 'alert',
};

@Component({
  selector: 'app-toast-host',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="toasts" aria-live="polite" aria-label="Thông báo nhanh">
      @for (toast of toasts.toasts(); track toast.id) {
        <div [class]="'toast tone-' + toast.tone" role="status">
          <app-icon class="t-icon" [name]="icon[toast.tone]" [size]="20" />
          <div class="t-body">
            <strong>{{ toast.title }}</strong>
            @if (toast.message) {
              <span>{{ toast.message }}</span>
            }
          </div>
          <button
            type="button"
            class="t-close"
            aria-label="Đóng thông báo"
            (click)="toasts.dismiss(toast.id)"
          >
            <app-icon name="x" [size]="16" />
          </button>
        </div>
      }
    </section>
  `,
  styles: `
    .toasts {
      position: fixed;
      right: 20px;
      bottom: 20px;
      z-index: 1000;
      display: flex;
      flex-direction: column;
      gap: 10px;
      width: min(380px, calc(100vw - 32px));
      pointer-events: none;
    }
    .toast {
      --t-accent: var(--primary-color);
      display: flex;
      align-items: flex-start;
      gap: 12px;
      padding: 14px 14px 14px 16px;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-md);
      background: var(--surface-color);
      box-shadow: var(--shadow-lg);
      color: var(--text-main);
      font-size: 0.9rem;
      line-height: 1.45;
      pointer-events: auto;
      animation: t-in 0.28s cubic-bezier(0.2, 0.9, 0.3, 1.2) both;
      position: relative;
      overflow: hidden;
    }
    .toast::before {
      content: '';
      position: absolute;
      inset: 0 auto 0 0;
      width: 4px;
      background: var(--t-accent);
    }
    .tone-success {
      --t-accent: var(--success-color);
    }
    .tone-error {
      --t-accent: var(--danger-color);
    }
    .tone-warning {
      --t-accent: var(--warning-color);
    }
    .t-icon {
      margin-top: 1px;
      color: var(--t-accent);
    }
    .t-body {
      display: flex;
      flex: 1;
      flex-direction: column;
      gap: 2px;
      min-width: 0;
    }
    .t-body span {
      color: var(--text-muted);
    }
    .t-close {
      flex: none;
      margin: -4px -4px 0 0;
      padding: 6px;
      border-radius: 6px;
      background: transparent;
      color: var(--text-faint);
    }
    .t-close:hover:not(:disabled) {
      background: var(--surface-alt);
      color: var(--text-main);
    }
    @keyframes t-in {
      from {
        opacity: 0;
        transform: translateY(12px) scale(0.98);
      }
    }
    @media (max-width: 600px) {
      .toasts {
        right: 16px;
        bottom: 16px;
      }
    }
  `,
})
export class ToastHostComponent {
  protected readonly toasts = inject(ToastService);
  protected readonly icon = ICON;
}
