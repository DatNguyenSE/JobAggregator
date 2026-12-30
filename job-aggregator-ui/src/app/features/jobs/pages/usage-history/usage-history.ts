import { ErrorViewPipe } from '../../../../shared/pipes/error-view.pipe';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { RunRowComponent } from '../../components/run-row/run-row';
import { vietnamDayLabel } from '../../utils/vietnam-day';
import { UsageDay, UsageRunItem } from '../../models/job.model';
import { JobService } from '../../services/job.service';

/** What each scrape run did, grouped by day: where it went, what it saved and whether it used a group slot. */
@Component({
  selector: 'app-usage-history',
  imports: [
    ErrorViewPipe,
    StatePanelComponent,
    IconComponent,
    RouterLink,
    LogoLoaderComponent,
    RunRowComponent,
  ],
  templateUrl: './usage-history.html',
  styleUrl: './usage-history.scss',
})
export class UsageHistoryPage {
  private readonly api = inject(JobService);
  private readonly destroyRef = inject(DestroyRef);

  readonly ranges = [
    { days: 7, label: '7 ngày' },
    { days: 30, label: '30 ngày' },
    { days: 90, label: '90 ngày' },
  ];
  readonly days = signal<UsageDay[]>([]);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly range = signal(30);
  readonly totals = computed(() => {
    const days = this.days();
    return {
      runs: days.reduce((sum, day) => sum + day.runs.length, 0),
      slots: days.reduce((sum, day) => sum + day.groupSlotsUsed, 0),
      newJobs: days.reduce((sum, day) => sum + day.newJobs, 0),
    };
  });

  constructor() {
    this.load();
  }

  load(days = this.range()): void {
    this.range.set(days);
    this.loading.set(true);
    this.error.set('');
    this.api
      .getUsage(days)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.loading.set(false)),
      )
      .subscribe({
        next: (response) => this.days.set(response.days),
        error: () => this.error.set('Không thể tải lịch sử sử dụng. Hãy thử lại.'),
      });
  }

  /** "Hôm nay", "Hôm qua" or "Thứ Sáu, 05/12/2026" for a yyyy-MM-dd day in Vietnam time. */
  dayLabel(date: string): string {
    return vietnamDayLabel(date);
  }

  isFacebook(run: UsageRunItem): boolean {
    return run.platform === 'facebook';
  }

  slotNote(run: UsageRunItem): string {
    if (run.usedGroupSlot) return 'Dùng 1 suất nhóm';
    return this.isFacebook(run) ? 'Cùng nhóm trong ngày, không tốn suất' : 'Không tốn suất nhóm';
  }
}
