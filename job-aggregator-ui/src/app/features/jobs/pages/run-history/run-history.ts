import { AlertComponent } from '../../../../shared/components/alert/alert';
import { ErrorViewPipe } from '../../../../shared/pipes/error-view.pipe';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { JobService } from '../../services/job.service';
import { JobWorkspaceFacade } from '../../services/job-workspace.facade';
import { RunHistoryItem, RunStatsResponse } from '../../models/job.model';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { RunStatsComponent } from '../../components/run-stats/run-stats';
import { RunRowComponent } from '../../components/run-row/run-row';
import { groupByVietnamDay, vietnamDayLabel } from '../../utils/vietnam-day';

/**
 * Scrape statistics of the account, then its recent runs grouped by day. A run that failed while processing
 * can be reprocessed from its saved data (no new scrape, no quota): only its failed and unfinished posts run.
 */
@Component({
  selector: 'app-run-history',
  imports: [
    AlertComponent,
    ErrorViewPipe,
    StatePanelComponent,
    IconComponent,
    RouterLink,
    LogoLoaderComponent,
    RunRowComponent,
    RunStatsComponent,
  ],
  providers: [JobWorkspaceFacade],
  templateUrl: './run-history.html',
  styleUrl: './run-history.scss',
})
export class RunHistoryPage {
  private readonly api = inject(JobService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly facade = inject(JobWorkspaceFacade);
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
  /** The run being reprocessed (one at a time: the server allows one running run per account). */
  readonly retryingId = signal<string | null>(null);
  /** Last reprocessing error, shown under that run. */
  readonly retryError = signal<{ id: string; message: string } | null>(null);

  constructor() {
    this.facade.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      const id = this.retryingId();
      if (!id) return;
      if (event.kind === 'error') {
        this.retryError.set({ id, message: event.message });
        if (event.terminal) this.retryingId.set(null);
        return;
      }
      const state = event.response;
      this.runs.update((rows) =>
        rows.map((row) =>
          row.id === id
            ? {
                ...row,
                status: state.status,
                canRetry: state.canRetry ?? false,
                fetchedCount: state.fetchedCount ?? row.fetchedCount,
                insertedCount: state.insertedCount ?? row.insertedCount,
                updatedCount: state.updatedCount ?? row.updatedCount,
                failedCount: state.failedCount ?? row.failedCount,
              }
            : row,
        ),
      );
      if (!state.isScraping) {
        // Settled: reload for the final counts and stop reason, and the statistics above.
        this.retryingId.set(null);
        this.load();
        this.loadStats();
      }
    });
    this.load();
    this.loadStats();
  }

  /** Reprocesses the run's saved data. Ignored while another run is being reprocessed. */
  retry(run: RunHistoryItem): void {
    if (this.retryingId() || !run.canRetry) return;
    this.retryError.set(null);
    this.retryingId.set(run.id);
    this.runs.update((rows) =>
      rows.map((row) => (row.id === run.id ? { ...row, status: 'processing' } : row)),
    );
    this.facade.retryRun(run.id);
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
