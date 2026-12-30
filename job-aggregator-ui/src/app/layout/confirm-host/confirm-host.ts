import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  effect,
  inject,
  viewChild,
} from '@angular/core';
import { ConfirmService } from '../../core/ui/confirm.service';
import { IconComponent } from '../../shared/components/icon/icon';

/** Renders the dialog requested through ConfirmService. Uses <dialog> for focus trapping and Esc handling. */
@Component({
  selector: 'app-confirm-host',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <dialog
      #dialog
      class="confirm"
      aria-labelledby="confirm-title"
      aria-describedby="confirm-message"
      (cancel)="$event.preventDefault(); confirm.answer(false)"
      (click)="onBackdrop($event)"
    >
      @if (confirm.request(); as req) {
        <div class="c-inner">
          <div class="c-head">
            <span class="c-icon" [class.danger]="req.danger" aria-hidden="true">
              <app-icon [name]="req.danger ? 'alert' : 'help'" [size]="22" />
            </span>
            <div>
              <h2 id="confirm-title">{{ req.title }}</h2>
              @if (req.message) {
                <p id="confirm-message">{{ req.message }}</p>
              }
            </div>
          </div>
          <div class="c-actions">
            <button type="button" class="btn btn-secondary" (click)="confirm.answer(false)">
              {{ req.cancelLabel ?? 'Huỷ' }}
            </button>
            <button
              type="button"
              class="btn"
              [class.btn-danger]="req.danger"
              [class.btn-primary]="!req.danger"
              (click)="confirm.answer(true)"
              autofocus
            >
              {{ req.confirmLabel ?? 'Xác nhận' }}
            </button>
          </div>
        </div>
      }
    </dialog>
  `,
  styles: `
    .confirm {
      width: min(440px, calc(100vw - 32px));
      padding: 0;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-lg);
      background: var(--surface-color);
      box-shadow: var(--shadow-lg);
      color: var(--text-main);
    }
    .confirm[open] {
      animation: c-in 0.2s ease-out both;
    }
    .confirm::backdrop {
      background: rgb(15 23 32 / 0.45);
      backdrop-filter: blur(2px);
    }
    .c-inner {
      padding: 24px;
    }
    .c-head {
      display: flex;
      gap: 16px;
    }
    .c-icon {
      display: grid;
      place-items: center;
      flex: none;
      width: 44px;
      height: 44px;
      border-radius: 50%;
      background: var(--primary-light);
      color: var(--primary-color);
    }
    .c-icon.danger {
      background: var(--danger-bg);
      color: var(--danger-color);
    }
    h2 {
      margin: 2px 0 6px;
      font-size: 1.1rem;
      font-weight: 700;
    }
    p {
      margin: 0;
      color: var(--text-muted);
      line-height: 1.55;
    }
    .c-actions {
      display: flex;
      justify-content: flex-end;
      gap: 10px;
      margin-top: 24px;
    }
    @keyframes c-in {
      from {
        opacity: 0;
        transform: translateY(8px) scale(0.98);
      }
    }
    @media (max-width: 480px) {
      .c-actions {
        flex-direction: column-reverse;
      }
      .c-actions .btn {
        width: 100%;
      }
    }
  `,
})
export class ConfirmHostComponent {
  protected readonly confirm = inject(ConfirmService);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  constructor() {
    effect(() => {
      const element = this.dialog().nativeElement;
      if (this.confirm.request()) {
        if (!element.open) element.showModal();
      } else if (element.open) {
        element.close();
      }
    });
  }

  protected onBackdrop(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) this.confirm.answer(false);
  }
}
