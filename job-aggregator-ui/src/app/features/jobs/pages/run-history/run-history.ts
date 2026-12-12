import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { JobService } from '../../services/job.service';
import { RunHistoryItem, RunStatsResponse } from '../../models/job.model';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { RunStatsComponent } from '../../components/run-stats/run-stats';
import { RunRowComponent } from '../../components/run-row/run-row';
import { groupByVietnamDay, vietnamDayLabel } from '../../utils/vietnam-day';

/** Scrape statistics of the account, then its recent runs grouped by day. Read only. */
@Component({
  selector: 'app-run-history',
  imports: [RouterLink, LogoLoaderComponent, RunRowComponent, RunStatsComponent],
  templateUrl: './run-history.html',
  styleUrl: './run-history.scss',
})
export class RunHistoryPage {
  private readonly api = inject(JobService);
  private readonly destroyRef = inject(DestroyRef);
  private listRequest?: Subscription;
  private statsRequest?: Subscription;
  /** Statistics range in days (7, 30 or 90). */
  readonly ranges = [7, 30, 90] as const;
  readonly days = signal<number>(30);
  readonly stats = signal<RunStatsResponse | null>(null);
  readonly statsLoading = signal(false);
  readonly statsError = signal('');
  readonly runs = signal<RunHistoryItem[]>([]);
  /** The current page of runs, grouped by Vietnam day like the usage history. */
  readonly runDays = computed(() => groupByVietnamDay(this.runs()));
  readonly page = signal(1);
  readonly hasMore = signal(false);
  readonly loading = signal(false);
  readonly error = signal('');

  constructor() {
    this.load();
    this.loadStats();
  }

  setDays(days: number): void {
    if (this.days() === days) return;
    this.days.set(days);
    this.loadStats();
  }

  loadStats(): void {
    this.statsRequest?.unsubscribe();
    this.statsLoading.set(true);
    this.statsError.set('');
    this.statsRequest = this.api
      .getRunStats(this.days())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (stats) => {
          this.stats.set(stats);
          this.statsLoading.set(false);
        },
        error: (error: unknown) => {
          this.statsLoading.set(false);
          this.statsError.set(
            error instanceof Error ? error.message : 'Không thể tải thống kê. Hãy thử lại.',
          );
        },
      });
  }

  load(page = this.page()): void {
    this.listRequest?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.listRequest = this.api
      .getRunHistory(page)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.runs.set(result.runs);
          this.page.set(result.page);
          this.hasMore.set(result.hasMore);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          this.loading.set(false);
          this.error.set(
            error instanceof Error ? error.message : 'Không thể tải lịch sử. Hãy thử lại.',
          );
        },
      });
  }

  dayLabel(date: string): string {
    return vietnamDayLabel(date);
  }
}
