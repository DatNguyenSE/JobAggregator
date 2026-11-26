import { DatePipe } from '@angular/common';
import {
  Component,
  DestroyRef,
  ElementRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/services/auth.service';
import { RunHistoryItem } from '../../features/jobs/models/job.model';
import { JobService } from '../../features/jobs/services/job.service';
import { IconComponent } from '../../shared/components/icon/icon';

const SEEN_KEY = 'job-aggregator.notifications-seen';
const STATUS_LABEL: Record<string, string> = {
  complete: 'Hoàn tất',
  partial: 'Hoàn tất một phần',
  failed: 'Thất bại',
};

/** Bell with a short list of finished scrape runs. Uses the run history API, nothing is stored server-side. */
@Component({
  selector: 'app-notifications',
  imports: [DatePipe, IconComponent, RouterLink],
  templateUrl: './notifications.html',
  styleUrl: './notifications.scss',
  host: {
    '(document:click)': 'closeOnOutsideClick($event)',
    '(keydown.escape)': 'open.set(false)',
  },
})
export class NotificationsComponent {
  private readonly auth = inject(AuthService);
  private readonly api = inject(JobService);
  private readonly host = inject(ElementRef<HTMLElement>);

  readonly open = signal(false);
  readonly loading = signal(false);
  private readonly runs = signal<RunHistoryItem[]>([]);
  private readonly seenAt = signal(this.readSeen());

  readonly items = computed(() =>
    this.runs()
      .filter((run) => run.completedAt)
      .slice(0, 6)
      .map((run) => ({
        id: run.id,
        title: `${run.platform} · ${STATUS_LABEL[run.status] ?? run.status}`,
        detail: run.groupName ? `Nhóm ${run.groupName}` : 'Tìm theo từ khóa',
        stats: `${run.insertedCount} tin mới, ${run.updatedCount} cập nhật${
          run.failedCount ? `, ${run.failedCount} lỗi` : ''
        }`,
        at: run.completedAt as string,
        failed: run.status === 'failed',
        unread: new Date(run.completedAt as string).getTime() > this.seenAt(),
      })),
  );
  readonly unreadCount = computed(() => this.items().filter((item) => item.unread).length);

  constructor() {
    const destroyed = inject(DestroyRef);
    let active = true;
    destroyed.onDestroy(() => (active = false));
    effect(() => {
      if (!this.auth.user()) return;
      untracked(() => {
        this.loading.set(true);
        this.api.getRunHistory(1).subscribe({
          next: (result) => {
            if (!active) return;
            this.runs.set(result.runs);
            this.loading.set(false);
          },
          error: () => active && this.loading.set(false),
        });
      });
    });
  }

  toggle(): void {
    const next = !this.open();
    this.open.set(next);
    if (next) this.markSeenLater();
  }

  closeOnOutsideClick(event: Event): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node))
      this.open.set(false);
  }

  // Keep the unread highlight visible while the panel is open, then clear it for next time.
  private markSeenLater(): void {
    const now = Date.now();
    try {
      localStorage.setItem(SEEN_KEY, String(now));
    } catch {
      /* Unread state then resets on reload; harmless. */
    }
    setTimeout(() => this.seenAt.set(now), 1500);
  }

  private readSeen(): number {
    try {
      return Number(localStorage.getItem(SEEN_KEY)) || 0;
    } catch {
      return 0;
    }
  }
}
