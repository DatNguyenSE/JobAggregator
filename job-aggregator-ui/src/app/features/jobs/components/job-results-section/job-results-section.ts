import { NgTemplateOutlet } from '@angular/common';
import { Component, input, output } from '@angular/core';
import { JobPost, JobSearchResponse } from '../../models/job.model';
import { JobTileComponent } from '../job-tile/job-tile';
import { RunResultsComponent } from '../run-results/run-results';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JobTileSkeletonComponent } from '../../../../shared/components/job-tile-skeleton/job-tile-skeleton';

/**
 * Results under the scrape form: the jobs the current run finds, or the saved jobs that match the form.
 * Both use the job tiles of the home page, so a job looks the same everywhere it is listed.
 */
@Component({
  selector: 'app-job-results-section',
  standalone: true,
  imports: [
    IconComponent,
    JobTileComponent,
    JobTileSkeletonComponent,
    NgTemplateOutlet,
    RunResultsComponent,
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
  /** 'scrape' lists only what the current run found; 'search' lists stored jobs. */
  readonly mode = input<'search' | 'scrape'>('search');
  readonly runJobs = input<JobPost[]>([]);
  readonly target = input(0);
  readonly viewSavedLabel = input('Xem tin đã lưu');

  readonly viewSaved = output<void>();
  readonly retry = output<void>();
  readonly pageChange = output<number>();

  protected readonly skeletons = [1, 2, 3];
}
