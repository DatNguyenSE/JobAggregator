import { Component, input, output } from '@angular/core';
import { JobPost } from '../../models/job.model';
import { JobCardComponent } from '../job-card/job-card';
import { IconComponent } from '../../../../shared/components/icon/icon';

@Component({
  selector: 'app-job-results-section',
  standalone: true,
  imports: [IconComponent, JobCardComponent],
  templateUrl: './job-results-section.html',
  styleUrl: './job-results-section.scss',
})
export class JobResultsSectionComponent {
  readonly isLoading = input(false);
  readonly message = input('');
  readonly messageIsError = input(false);
  readonly showRetry = input(false);
  readonly hasSearched = input(false);
  readonly jobs = input<JobPost[]>([]);
  readonly page = input(1);
  readonly hasMore = input(false);
  readonly expandedJobIds = input<ReadonlySet<string>>(new Set());
  readonly newScrapedJobIds = input<ReadonlySet<string>>(new Set());

  readonly retry = output<void>();
  readonly pageChange = output<number>();
  readonly toggleJob = output<string>();
  readonly expandAll = output<void>();
  readonly collapseAll = output<void>();
}
