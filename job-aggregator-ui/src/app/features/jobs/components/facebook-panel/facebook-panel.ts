import { DatePipe } from '@angular/common';
import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FacebookGroup } from '../../models/job.model';
import { buildFacebookGroupSearchUrl } from '../../services/facebook-url';
import { IconComponent } from '../../../../shared/components/icon/icon';

@Component({
  selector: 'app-facebook-panel',
  standalone: true,
  imports: [IconComponent, DatePipe, FormsModule],
  templateUrl: './facebook-panel.html',
  styleUrl: './facebook-panel.scss',
})
export class FacebookPanelComponent {
  readonly canScrape = input(false);
  readonly isLoading = input(false);
  readonly groups = input<FacebookGroup[]>([]);
  readonly selectedGroup = input<FacebookGroup | undefined>(undefined);
  readonly groupPage = input(1);
  readonly groupsHaveMore = input(false);
  readonly groupsLoading = input(false);
  readonly groupMessage = input('');
  readonly facebookUrlHistory = input<string[]>([]);

  readonly fbSearchText = model('');
  readonly showScrapeForm = model(false);
  readonly facebookGroupUrl = model('');
  readonly facebookGroupSearchKeyword = model('');
  readonly facebookUrlError = model('');

  readonly loadGroups = output<number>();
  readonly selectGroup = output<FacebookGroup>();
  readonly newGroup = output<void>();
  readonly searchSaved = output<void>();
  readonly changeGroup = output<void>();

  showFacebookHistory = false;

  /** Lets the user reopen the saved-group list while filling in the new-group form. */
  readonly catalogExpanded = signal(false);

  /** True while the user is adding a brand-new group (no saved group selected). */
  readonly newGroupMode = computed(
    () => this.canScrape() && this.showScrapeForm() && !this.selectedGroup(),
  );

  /** Switches a selected group between searching saved jobs and fetching new ones. */
  chooseMode(fetchNew: boolean): void {
    this.showScrapeForm.set(fetchNew && this.canScrape());
  }

  openNewGroup(): void {
    this.catalogExpanded.set(false);
    this.newGroup.emit();
  }

  backToCatalog(): void {
    this.catalogExpanded.set(false);
    this.facebookUrlError.set('');
    this.showScrapeForm.set(false);
  }

  get facebookGroupSearchUrl(): string | null {
    return buildFacebookGroupSearchUrl(this.facebookGroupUrl(), this.facebookGroupSearchKeyword());
  }

  selectFacebookUrl(url: string): void {
    this.facebookGroupUrl.set(url);
    this.facebookUrlError.set('');
    this.showFacebookHistory = false;
  }

  closeFacebookHistory(event: FocusEvent): void {
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
      this.showFacebookHistory = false;
    }
  }
}
