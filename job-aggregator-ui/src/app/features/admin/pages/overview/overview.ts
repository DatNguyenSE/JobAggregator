import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { StatCardComponent } from '../../components/stat-card/stat-card';
import { SEEDED_SCRAPE_TREND } from '../../data/overview.seed';
import {
  AdminUsersService,
  CatalogSettings,
  ManagedUser,
  Policy,
} from '../../services/admin-users.service';
import { JobService } from '../../../jobs/services/job.service';
import { RunHistoryItem } from '../../../jobs/models/job.model';
import { IconComponent } from '../../../../shared/components/icon/icon';

const RUN_LABELS: Record<string, string> = {
  pending: 'Đang chờ',
  scraping: 'Đang cào',
  processing: 'Đang xử lý',
  complete: 'Hoàn tất',
  partial: 'Một phần',
  failed: 'Có lỗi',
};

/** Admin landing tab: KPIs and lists come from the API; the trend chart uses sample data. */
@Component({
  selector: 'app-admin-overview',
  imports: [DatePipe, RouterLink, IconComponent, StatCardComponent],
  templateUrl: './overview.html',
  styleUrl: './overview.scss',
})
export class AdminOverview {
  private readonly admin = inject(AdminUsersService);
  private readonly jobs = inject(JobService);

  readonly trend = SEEDED_SCRAPE_TREND;
  readonly trendMax = Math.max(...SEEDED_SCRAPE_TREND.map((p) => p.vieclam24h + p.facebook));
  readonly trendTotal = SEEDED_SCRAPE_TREND.reduce((sum, p) => sum + p.vieclam24h + p.facebook, 0);

  readonly users = signal<ManagedUser[]>([]);
  readonly hasMoreUsers = signal(false);
  readonly runs = signal<RunHistoryItem[]>([]);
  readonly policy = signal<Policy | null>(null);
  readonly catalog = signal<CatalogSettings | null>(null);
  readonly loading = signal(true);
  readonly failures = signal<string[]>([]);

  readonly proCount = computed(
    () => this.users().filter((u) => u.subscription?.planCode === 'Pro').length,
  );
  readonly suspendedCount = computed(
    () => this.users().filter((u) => u.status === 'Suspended').length,
  );
  readonly accountsValue = computed(
    () => `${this.users().length}${this.hasMoreUsers() ? '+' : ''}`,
  );
  readonly successRate = computed(() => {
    const rows = this.runs();
    if (!rows.length) return '—';
    const done = rows.filter((r) => r.status === 'complete').length;
    return `${Math.round((done / rows.length) * 100)}%`;
  });
  readonly latestUsers = computed(() => this.users().slice(0, 5));
  readonly latestRuns = computed(() => this.runs().slice(0, 5));

  constructor() {
    let pending = 4;
    const settle = () => {
      pending -= 1;
      if (pending === 0) this.loading.set(false);
    };
    const fail = (what: string) => () => {
      this.failures.update((list) => [...list, what]);
      settle();
    };

    this.admin
      .users(1)
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (r) => {
          this.users.set(r.users);
          this.hasMoreUsers.set(r.hasMore);
          settle();
        },
        error: fail('danh sách người dùng'),
      });
    this.admin
      .policies()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (p) => {
          this.policy.set(p.find((x) => x.code === 'Pro') ?? null);
          settle();
        },
        error: fail('hạn mức Pro'),
      });
    this.admin
      .catalogSettings()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (c) => {
          this.catalog.set(c);
          settle();
        },
        error: fail('thời hạn tin'),
      });
    this.jobs
      .getRunHistory(1)
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (r) => {
          this.runs.set(r.runs);
          settle();
        },
        error: fail('lịch sử cào'),
      });
  }

  barHeight(value: number): number {
    return (value / this.trendMax) * 100;
  }

  userLabel(user: ManagedUser): string {
    return user.displayName?.trim() || user.email?.split('@')[0]?.trim() || 'Tài khoản';
  }

  initials(user: ManagedUser): string {
    return this.userLabel(user).slice(0, 2).toUpperCase();
  }

  runTitle(run: RunHistoryItem): string {
    return run.groupName || (run.platform === 'facebook' ? 'Facebook' : 'Việc Làm 24h');
  }

  runLabel(status: string): string {
    return RUN_LABELS[status] ?? status;
  }

  runTone(status: string): 'success' | 'warning' | 'danger' | 'neutral' {
    if (status === 'complete') return 'success';
    if (status === 'partial') return 'warning';
    if (status === 'failed') return 'danger';
    return 'neutral';
  }
}
