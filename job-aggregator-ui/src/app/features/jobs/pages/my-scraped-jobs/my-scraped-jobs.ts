import { CompanyAvatarComponent } from '../../../../shared/components/company-avatar/company-avatar';
import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { ScrapedJobsPage } from '../../models/job.model';
import { JobService } from '../../services/job.service';

import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';

@Component({
  selector: 'app-my-scraped-jobs',
  imports: [DatePipe, RouterLink, CompanyAvatarComponent, LogoLoaderComponent],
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
          this.error.set('Không thể tải danh sách tin đã cào.');
        },
      });
  }

  get hasFilters(): boolean {
    return !!(this.filters.keyword || this.filters.platform);
  }
}
