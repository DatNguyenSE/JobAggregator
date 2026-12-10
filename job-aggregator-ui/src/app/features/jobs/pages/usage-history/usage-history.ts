import { DatePipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { UsageDay, UsageRunItem } from '../../models/job.model';
import { JobService } from '../../services/job.service';
import { matchedText, stopReasonText } from '../../stop-reason';

const STATUS_TEXT: Record<string, string> = {
  pending: 'Đang chờ',
  scraping: 'Đang lấy tin',
  processing: 'Đang xử lý',
  complete: 'Hoàn tất',
  partial: 'Hoàn tất một phần',
  failed: 'Lỗi',
};

/** What each scrape run did, grouped by day: where it went, what it saved and whether it used a group slot. */
@Component({
  selector: 'app-usage-history',
  imports: [DatePipe, IconComponent, RouterLink, LogoLoaderComponent],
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
    const vietnamToday = new Date(Date.now() + 7 * 3_600_000).toISOString().slice(0, 10);
    const diff = Math.round((Date.parse(vietnamToday) - Date.parse(date)) / 86_400_000);
    if (diff === 0) return 'Hôm nay';
    if (diff === 1) return 'Hôm qua';
    const parsed = new Date(`${date}T00:00:00Z`);
    const weekday = new Intl.DateTimeFormat('vi-VN', { weekday: 'long', timeZone: 'UTC' }).format(
      parsed,
    );
    const [year, month, day] = date.split('-');
    return `${weekday.charAt(0).toUpperCase()}${weekday.slice(1)}, ${day}/${month}/${year}`;
  }

  isFacebook(run: UsageRunItem): boolean {
    return run.platform === 'facebook';
  }

  target(run: UsageRunItem): string {
    if (this.isFacebook(run)) return run.groupName || 'Nhóm Facebook';
    return run.keyword ? `Từ khóa "${run.keyword}"` : 'Vieclam24h';
  }

  detail(run: UsageRunItem): string {
    if (this.isFacebook(run)) {
      return run.keyword ? `Tìm theo từ khóa "${run.keyword}"` : 'Đọc các bài mới nhất của nhóm';
    }
    return run.location ? `Vieclam24h · ${run.location}` : 'Vieclam24h · toàn quốc';
  }

  matched(run: UsageRunItem): string {
    return matchedText(run.matchedCount, run.requestedLimit);
  }

  stopReason(run: UsageRunItem): string {
    return stopReasonText(run.stopReason);
  }

  statusText(status: string): string {
    return STATUS_TEXT[status] ?? status;
  }

  slotNote(run: UsageRunItem): string {
    if (run.usedGroupSlot) return 'Dùng 1 suất nhóm';
    return this.isFacebook(run) ? 'Cùng nhóm trong ngày, không tốn suất' : 'Không tốn suất nhóm';
  }
}
