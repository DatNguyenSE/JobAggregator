import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { JobService } from '../../services/job.service';
import { JobWorkspaceFacade } from '../../services/job-workspace.facade';
import { JobSearchResponse, RunHistoryItem, RunStatsResponse } from '../../models/job.model';
import { matchedText, stopReasonText } from '../../stop-reason';

import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { RunStatsComponent } from '../../components/run-stats/run-stats';
import { RunRowComponent } from '../../components/run-row/run-row';
import { groupByVietnamDay, vietnamDayLabel } from '../../utils/vietnam-day';

@Component({
  selector: 'app-run-history',
  imports: [DatePipe, RouterLink, LogoLoaderComponent, RunRowComponent, RunStatsComponent],
  providers: [JobWorkspaceFacade],
  templateUrl: './run-history.html',
  styleUrl: './run-history.scss',
})
export class RunHistoryPage {
  private readonly api = inject(JobService);
  private readonly facade = inject(JobWorkspaceFacade);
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
  readonly selected = signal<RunHistoryItem | null>(null);
  readonly response = signal<JobSearchResponse | null>(null);
  readonly detailBusy = signal(false);
  readonly detailError = signal('');
  readonly labels: Record<string, string> = {
    pending: 'Đang chờ',
    scraping: 'Đang cào',
    processing: 'Đang xử lý',
    complete: 'Hoàn tất',
    partial: 'Hoàn tất một phần',
    failed: 'Có lỗi',
  };

  constructor() {
    this.facade.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      if (event.kind === 'error') {
        this.detailBusy.set(false);
        this.detailError.set(event.message);
        if (event.terminal) this.response.set(null);
        return;
      }
      this.detailBusy.set(false);
      this.detailError.set('');
      this.response.set(event.response);
      const current = this.selected();
      if (!current) return;
      const updated: RunHistoryItem = {
        ...current,
        status: event.response.status,
        message: event.response.message ?? null,
        canRetry: event.response.canRetry ?? false,
        fetchedCount: event.response.fetchedCount ?? current.fetchedCount,
        insertedCount: event.response.insertedCount ?? current.insertedCount,
        updatedCount: event.response.updatedCount ?? current.updatedCount,
        failedCount: event.response.failedCount ?? current.failedCount,
      };
      this.selected.set(updated);
      this.runs.update((rows) => rows.map((row) => (row.id === updated.id ? updated : row)));
    });
    this.load();
    this.loadStats();
  }

  setDays(days: number): void {
    if (this.days() === days) return;
    this.days.set(days);
    this.loadStats();
  }

  /** Reloads both the statistics and the current page of runs. */
  refresh(): void {
    this.loadStats();
    this.load();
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
  matched(run: RunHistoryItem): string {
    return matchedText(run.matchedCount, run.requestedLimit);
  }

  stopReason(run: RunHistoryItem): string {
    return stopReasonText(run.stopReason);
  }

  open(run: RunHistoryItem): void {
    this.selected.set(run);
    this.response.set(null);
    this.detailError.set('');
    this.detailBusy.set(true);
    this.facade.resume(run.id);
  }

  retry(): void {
    if (this.detailBusy() || !this.response()?.canRetry || this.response()?.isScraping) return;
    this.detailBusy.set(true);
    this.detailError.set('');
    this.facade.retry();
  }

  close(): void {
    this.facade.cancel();
    this.selected.set(null);
    this.response.set(null);
    this.detailError.set('');
    this.detailBusy.set(false);
  }
}
