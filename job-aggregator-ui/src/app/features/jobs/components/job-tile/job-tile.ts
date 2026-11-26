import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { JobPost } from '../../models/job.model';

/** Compact job card for browsing the stored job catalog. */
@Component({
  selector: 'app-job-tile',
  imports: [DatePipe],
  templateUrl: './job-tile.html',
  styleUrl: './job-tile.scss',
})
export class JobTileComponent {
  readonly job = input.required<JobPost>();

  readonly isFacebook = computed(() => this.job().platform?.toLowerCase() === 'facebook');
  readonly sourceLabel = computed(() => (this.isFacebook() ? 'Facebook' : 'Vieclam24h'));
  readonly snippet = computed(() => this.job().jobInfo || this.job().requirements || '');
  readonly roles = computed(() => (this.job().roles ?? []).slice(0, 3));
}
