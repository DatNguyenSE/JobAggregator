import { DecimalPipe } from '@angular/common';
import { Component, computed, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ScraperTab } from '../../services/job-search-session.service';
import { IconComponent } from '../../../../shared/components/icon/icon';

@Component({
  selector: 'app-scrape-limit-controls',
  standalone: true,
  imports: [IconComponent, DecimalPipe, FormsModule],
  templateUrl: './scrape-limit-controls.html',
  styleUrl: './scrape-limit-controls.scss',
})
export class ScrapeLimitControlsComponent {
  readonly activeTab = input<ScraperTab>('vieclam24h');
  readonly showScrapeControls = input(false);
  readonly postLimit = input(20);
  readonly isLoading = input(false);
  readonly hasFacebookKeyword = input(false);
  readonly limitTagLabel = input('Giới hạn gói');

  readonly maxJobs = model(10);
  readonly searchRequested = output<void>();
  readonly scrape = output<void>();

  /** Filled share of the slider track, used to colour the track up to the thumb. */
  readonly fillPercent = computed(() => {
    const span = Math.max(1, this.postLimit() - 1);
    return Math.min(100, Math.max(0, ((this.maxJobs() - 1) / span) * 100));
  });
}
