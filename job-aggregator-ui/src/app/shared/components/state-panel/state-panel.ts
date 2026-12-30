import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { ErrorKind, ErrorView } from '../../../core/errors/error-view';
import { IconComponent, IconName } from '../icon/icon';

export type StateTone = 'danger' | 'warning' | 'info' | 'neutral' | 'success';

const KIND_ICON: Record<ErrorKind, IconName> = {
  offline: 'wifiOff',
  timeout: 'hourglass',
  session: 'lock',
  forbidden: 'shield',
  notFound: 'searchX',
  conflict: 'refresh',
  rateLimit: 'clock',
  validation: 'alert',
  server: 'cloudAlert',
  unknown: 'alert',
};

/** Icons for codes whose situation is clearer than the general kind. */
const CODE_ICON: Partial<Record<string, IconName>> = {
  account_check_unavailable: 'userCheck',
  google_link_required: 'link',
};

const KIND_TONE: Partial<Record<ErrorKind, StateTone>> = {
  offline: 'warning',
  timeout: 'warning',
  session: 'info',
  rateLimit: 'warning',
  conflict: 'info',
  notFound: 'neutral',
};

/**
 * One place for "something is not here": an error, an empty list, a missing page.
 * Shows an icon, a headline, a plain explanation, optional next steps, and the actions projected inside it.
 *
 *   <app-state-panel [view]="errorView">
 *     <button class="btn btn-primary" (click)="retry()">Thử lại</button>
 *   </app-state-panel>
 */
@Component({
  selector: 'app-state-panel',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '[class]': "'state-panel tone-' + resolvedTone() + ' size-' + size()",
    '[attr.role]':
      "resolvedTone() === 'danger' || resolvedTone() === 'warning' ? 'alert' : 'status'",
  },
  template: `
    <span class="sp-icon" aria-hidden="true">
      <app-icon [name]="resolvedIcon()" [size]="size() === 'compact' ? 20 : 26" />
    </span>
    <div class="sp-body">
      <h2 class="sp-title">{{ resolvedTitle() }}</h2>
      @if (resolvedMessage()) {
        <p class="sp-message">{{ resolvedMessage() }}</p>
      }
      @if (resolvedHints().length) {
        <ul class="sp-hints">
          @for (hint of resolvedHints(); track hint) {
            <li>{{ hint }}</li>
          }
        </ul>
      }
      <div class="sp-actions"><ng-content /></div>
      @if (view()?.reference && showReference()) {
        <p class="sp-ref">
          Mã lỗi: <code>{{ view()?.reference }}</code>
        </p>
      }
    </div>
  `,
  styleUrl: './state-panel.scss',
})
export class StatePanelComponent {
  /** A described error. Fills icon, tone, title, message and hints unless they are set explicitly. */
  readonly view = input<ErrorView | null>(null);
  readonly tone = input<StateTone | null>(null);
  readonly icon = input<IconName | null>(null);
  readonly heading = input('');
  readonly message = input('');
  readonly hints = input<readonly string[] | null>(null);
  /** page: centred, generous; section: inside a content area; compact: a row inside a card. */
  readonly size = input<'page' | 'section' | 'compact'>('section');
  readonly showReference = input(true);

  protected readonly resolvedTone = computed<StateTone>(() => {
    const view = this.view();
    if (this.tone()) return this.tone()!;
    if (view?.reference === 'account_check_unavailable') return 'warning';
    return view ? (KIND_TONE[view.kind] ?? 'danger') : 'neutral';
  });
  protected readonly resolvedIcon = computed<IconName>(() => {
    const view = this.view();
    const byCode = view?.reference ? CODE_ICON[view.reference] : undefined;
    return this.icon() ?? byCode ?? (view ? KIND_ICON[view.kind] : 'inbox');
  });
  protected readonly resolvedTitle = computed(() => this.heading() || this.view()?.title || '');
  protected readonly resolvedMessage = computed(() => this.message() || this.view()?.message || '');
  protected readonly resolvedHints = computed(
    () => this.hints() ?? (this.size() === 'compact' ? [] : (this.view()?.hints ?? [])),
  );
}
