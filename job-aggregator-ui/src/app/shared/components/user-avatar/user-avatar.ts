import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

/** "Nguyễn Văn An" -> "NA", "an@gmail.com" -> "AG", "" -> "?". */
export function initialsOf(name: string | null | undefined): string {
  const parts = (name ?? '').split(/[\s@._-]+/).filter(Boolean);
  if (!parts.length) return '?';
  const letters =
    parts.length > 1 ? parts[0][0] + parts[parts.length - 1][0] : parts[0].slice(0, 2);
  return letters.toLocaleUpperCase('vi-VN');
}

/**
 * The signed-in user's picture, or their initials when there is none or it fails to load.
 * Pro accounts get a glowing green ring so the plan is visible at a glance.
 */
@Component({
  selector: 'app-user-avatar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="avatar" [class.pro]="pro()" [style.--size.px]="size()">
      <span class="face">
        @if (showImage()) {
          <img
            [src]="src()"
            alt=""
            referrerpolicy="no-referrer"
            (error)="failedSrc.set(src() ?? '')"
          />
        } @else {
          <span class="initials" aria-hidden="true">{{ initials() }}</span>
        }
      </span>
    </span>
  `,
  styleUrl: './user-avatar.scss',
})
export class UserAvatarComponent {
  /** Display name or email, used for the initials. */
  readonly name = input<string | null | undefined>('');
  /** Picture URL. Empty means initials only. */
  readonly src = input<string | null | undefined>('');
  /** True for an active Pro plan. */
  readonly pro = input(false);
  /** Diameter in pixels. */
  readonly size = input(36);

  /** The URL that last failed, so a new URL gets a fresh try. */
  protected readonly failedSrc = signal('');
  protected readonly initials = computed(() => initialsOf(this.name()));
  protected readonly showImage = computed(() => !!this.src() && this.src() !== this.failedSrc());
}
