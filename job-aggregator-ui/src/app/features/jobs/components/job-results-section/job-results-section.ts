import { Component, input, output } from '@angular/core';
import { JobPost, JobSearchResponse } from '../../models/job.model';
import { ScrapeProgressComponent } from '../scrape-progress/scrape-progress';
import { JobCardComponent } from '../job-card/job-card';
import { RunResultsComponent } from '../run-results/run-results';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';

@Component({
  selector: 'app-job-results-section',
  standalone: true,
  imports: [
    IconComponent,
    JobCardComponent,
    ScrapeProgressComponent,
    RunResultsComponent,
    LogoLoaderComponent,
  ],
  templateUrl: './job-results-section.html',
  styleUrl: './job-results-section.scss',
})
export class JobResultsSectionComponent {
  readonly isLoading = input(false);
  readonly message = input('');
  readonly messageIsError = input(false);
  readonly showRetry = input(false);
  readonly progress = input<JobSearchResponse | null>(null);
  readonly hasSearched = input(false);
  readonly jobs = input<JobPost[]>([]);
  readonly page = input(1);
  readonly hasMore = input(false);
  readonly expandedJobIds = input<ReadonlySet<string>>(new Set());
  readonly newScrapedJobIds = input<ReadonlySet<string>>(new Set());
  /** 'scrape' lists only what the current run found; 'search' lists stored jobs. */
  readonly mode = input<'search' | 'scrape'>('search');
  readonly runJobs = input<JobPost[]>([]);
  readonly target = input(0);
  readonly viewSavedLabel = input('Xem tin đã lưu');

  readonly viewSaved = output<void>();
  readonly retry = output<void>();
  readonly pageChange = output<number>();
  readonly toggleJob = output<string>();
  readonly expandAll = output<void>();
  readonly collapseAll = output<void>();
}
