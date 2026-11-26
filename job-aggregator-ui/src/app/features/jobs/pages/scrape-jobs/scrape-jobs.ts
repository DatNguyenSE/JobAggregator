import { Component } from '@angular/core';
import { ScrapeWorkspaceComponent } from '../../components/scrape-workspace/scrape-workspace';

/** Scrape page: search saved jobs and trigger scraping. Admin controls stay in the dashboard. */
@Component({
  selector: 'app-scrape-jobs-page',
  imports: [ScrapeWorkspaceComponent],
  template: '<app-scrape-workspace />',
})
export class ScrapeJobsPage {}
