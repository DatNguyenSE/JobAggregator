import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { ScrapeWorkspaceComponent } from '../../components/scrape-workspace/scrape-workspace';
import { ScraperTab } from '../../services/job-search-session.service';

/**
 * Scrape page for one source. The sidebar picks the source (`/scrape/facebook` or `/scrape/vieclam24h`),
 * so the page shows only that source. Admin controls stay in the dashboard.
 */
@Component({
  selector: 'app-scrape-jobs-page',
  imports: [ScrapeWorkspaceComponent],
  template: '<app-scrape-workspace [source]="source()" />',
})
export class ScrapeJobsPage {
  readonly source = toSignal(
    inject(ActivatedRoute).data.pipe(
      map((data): ScraperTab => (data['source'] === 'facebook' ? 'facebook' : 'vieclam24h')),
    ),
    { initialValue: 'vieclam24h' as ScraperTab },
  );
}
