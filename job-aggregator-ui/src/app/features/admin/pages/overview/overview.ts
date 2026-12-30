import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { StatCardComponent } from '../../components/stat-card/stat-card';
import {
  AdminUsersService,
  CatalogSettings,
  ManagedUser,
  OverviewStats,
  Policy,
} from '../../services/admin-users.service';
import { JobService } from '../../../jobs/services/job.service';
import { RunHistoryItem } from '../../../jobs/models/job.model';
import { shortDay } from '../../../jobs/utils/run-stats';
import { IconComponent } from '../../../../shared/components/icon/icon';

/** The period the KPIs and the chart cover. */
const OVERVIEW_DAYS = 7;

const WEEKDAYS = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];

const RUN_LABELS: Record<string, string> = {
  pending: 'Đang chờ',
  scraping: 'Đang cào',
  processing: 'Đang xử lý',
  complete: 'Hoàn tất',
  partial: 'Một phần',
  failed: 'Có lỗi',
};

/** One column of the trend chart: segment heights in percent of the busiest day. */
interface TrendPoint {
  date: string;
  /** Weekday under the bar, e.g. "T2". */
  label: string;
  /** "T2 28/12: 12 tin Việc Làm 24h, 3 tin Facebook", for the tooltip and screen readers. */
  summary: string;
  vieclam24hPercent: number;
  facebookPercent: number;
}

/** 1234 -> "1.2K", 2500000 -> "2.5M". */
function compact(value: number): string {
  if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(1)}M`;
  if (value >= 1_000) return `${(value / 1_000).toFixed(1)}K`;
  return `${value}`;
}
/** "2026-12-28" -> "T2". The value is a calendar day, so it is read as UTC: the weekday is the same in any time zone. */
function weekday(date: string): string {
  return WEEKDAYS[new Date(`${date}T00:00:00Z`).getUTCDay()] ?? shortDay(date);
}

/**
 * Admin landing tab. The KPIs and the trend chart are system-wide figures from GET /api/admin/overview;
 * the two lists are the first page of accounts and the signed-in administrator's own runs.
 */
@Component({
  selector: 'app-admin-overview',
  imports: [DatePipe, RouterLink, IconComponent, StatCardComponent],
  templateUrl: './overview.html',
  styleUrl: './overview.scss',
})
export class AdminOverview {
  private readonly admin = inject(AdminUsersService);
  private readonly jobs = inject(JobService);

  readonly stats = signal<OverviewStats | null>(null);
  readonly users = signal<ManagedUser[]>([]);
  readonly runs = signal<RunHistoryItem[]>([]);
  readonly policy = signal<Policy | null>(null);
  readonly catalog = signal<CatalogSettings | null>(null);
  readonly loading = signal(true);
  readonly failures = signal<string[]>([]);

  readonly accounts = computed(() => this.stats()?.accounts ?? null);
  readonly period = computed(() => `${this.stats()?.days ?? OVERVIEW_DAYS} ngày gần nhất`);
  /** Share of finished runs that ended complete; runs still in progress are left out. */
  readonly successRate = computed(() => {
    const runs = this.stats()?.runs;
    if (!runs) return '—';
    const finished = runs.complete + runs.partial + runs.failed;
    return finished ? `${Math.round((runs.complete / finished) * 100)}%` : '—';
  });
  readonly trend = computed<TrendPoint[]>(() => {
    const daily = this.stats()?.daily ?? [];
    const top = Math.max(1, ...daily.map((day) => day.vieclam24h + day.facebook));
    return daily.map((day) => {
      const label = weekday(day.date);
      return {
        date: day.date,
        label,
        summary:
          `${label} ${shortDay(day.date)}: ${day.vieclam24h} tin Việc Làm 24h, ` +
          `${day.facebook} tin Facebook`,
        vieclam24hPercent: (day.vieclam24h / top) * 100,
        facebookPercent: (day.facebook / top) * 100,
      };
    });
  });
  /** Apify's charge for the period, e.g. "$1.25". */
  readonly apifyCost = computed(() => {
    const costs = this.stats()?.costs;
    return costs ? `$${costs.apifyUsd.toFixed(2)}` : '—';
  });
  /** The model's tokens of the period, e.g. "Bedrock: 120K token vào, 8K ra". */
  readonly modelTokens = computed(() => {
    const costs = this.stats()?.costs;
    if (!costs) return 'Chi phí Apify của các lượt cào';
    return `Bedrock: ${compact(costs.modelInputTokens)} token vào, ${compact(costs.modelOutputTokens)} ra`;
  });
  readonly trendTotal = computed(() =>
    (this.stats()?.daily ?? []).reduce((sum, day) => sum + day.vieclam24h + day.facebook, 0),
  );
  readonly latestUsers = computed(() => this.users().slice(0, 5));
  readonly latestRuns = computed(() => this.runs().slice(0, 5));

  constructor() {
    let pending = 5;
    const settle = () => {
      pending -= 1;
      if (pending === 0) this.loading.set(false);
    };
    const fail = (what: string) => () => {
      this.failures.update((list) => [...list, what]);
      settle();
    };

    this.admin
      .overview(OVERVIEW_DAYS)
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (stats) => {
          this.stats.set(stats);
          settle();
        },
        error: fail('số liệu tổng quan'),
      });
    this.admin
      .users(1)
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (r) => {
          this.users.set(r.users);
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
