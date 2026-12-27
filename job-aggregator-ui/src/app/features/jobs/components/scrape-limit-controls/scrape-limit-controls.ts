import { Component, input, model, output } from '@angular/core';
import { ScraperTab } from '../../services/job-search-session.service';
import { IconComponent } from '../../../../shared/components/icon/icon';

/** The bottom of the scrape form: how many jobs to fetch, and the buttons that act on the form. */
@Component({
  selector: 'app-scrape-limit-controls',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './scrape-limit-controls.html',
  styleUrl: './scrape-limit-controls.scss',
})
export class ScrapeLimitControlsComponent {
  readonly activeTab = input<ScraperTab>('vieclam24h');
  readonly showScrapeControls = input(false);
  readonly postLimit = input(20);
  readonly isLoading = input(false);
  readonly hasFacebookKeyword = input(false);

  readonly maxJobs = model(10);
  readonly searchRequested = output<void>();
  readonly scrape = output<void>();

  /** Keeps the count a whole number between 1 and the plan's limit. */
  protected setCount(value: number): void {
    if (!Number.isFinite(value)) return;
    this.maxJobs.set(Math.min(this.postLimit(), Math.max(1, Math.round(value))));
  }

  /** A typed count is checked when the field is left, and the field shows what was kept. */
  protected commit(event: Event): void {
    const field = event.target as HTMLInputElement;
    this.setCount(field.valueAsNumber);
    field.value = String(this.maxJobs());
  }
}
