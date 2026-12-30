import { ErrorViewPipe } from '../../../../shared/pipes/error-view.pipe';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { CompanyAvatarComponent } from '../../../../shared/components/company-avatar/company-avatar';
import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { ScrapedJobsPage } from '../../models/job.model';
import { JobService } from '../../services/job.service';
import { formatPosted, formatSalary } from '../../utils/job-format';

import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';

@Component({
  selector: 'app-my-scraped-jobs',
  imports: [
    ErrorViewPipe,
    StatePanelComponent,
    IconComponent,
    DatePipe,
    RouterLink,
    CompanyAvatarComponent,
    LogoLoaderComponent,
  ],
  templateUrl: './my-scraped-jobs.html',
  styleUrl: './my-scraped-jobs.scss',
})
export class MyScrapedJobsPage {
  private readonly api = inject(JobService);
  private readonly destroyRef = inject(DestroyRef);
  private request?: Subscription;
  private filters = { platform: '', keyword: '' };
  private requestedPage = 1;
  readonly result = signal<ScrapedJobsPage | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');

  constructor() {
    this.load(1);
  }

  filter(platform: string, keyword: string): void {
    this.filters = { platform, keyword: keyword.trim() };
    this.load(1);
  }

  load(page = this.requestedPage): void {
    this.request?.unsubscribe();
    this.requestedPage = page;
    this.loading.set(true);
    this.error.set('');
    this.request = this.api
      .getMyScrapedJobs(page, this.filters.platform, this.filters.keyword)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.result.set(result);
          this.loading.set(false);
        },
        error: () => {
          this.loading.set(false);
          this.error.set('Không thể tải danh sách tin đã lấy.');
        },
      });
  }

  sourceLabel(platform: string): string {
    return platform === 'facebook'
      ? 'Facebook'
      : platform === 'vieclam24h'
        ? 'Vieclam24h'
        : platform;
  }

  /** "6000000 - 13000000 VNĐ" becomes "6 - 13 triệu". */
  salary(raw: string | null): string {
    return raw ? formatSalary(raw) : '';
  }

  /** "3 ngày trước" reads faster than a timestamp; the exact time is in the tooltip. */
  posted(value: string): string {
    return formatPosted(value) || value;
  }

  get hasFilters(): boolean {
    return !!(this.filters.keyword || this.filters.platform);
  }
}
