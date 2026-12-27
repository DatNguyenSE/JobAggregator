import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, input, model, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FacebookGroup } from '../../models/job.model';
import { NO_PROVINCE } from '../../services/job-search-session.service';
import {
  FACEBOOK_URL_ERROR,
  buildFacebookGroupSearchUrl,
  extractFacebookLink,
  facebookGroupToken,
  isFacebookShareLink,
  normalizeFacebookUrl,
} from '../../services/facebook-url';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import {
  SelectFilterComponent,
  SelectOption,
} from '../../../../shared/components/select-filter/select-filter';

/**
 * The Facebook half of the scrape form, in three states: pick a saved group, work with the chosen group
 * (its saved jobs, or fetch new ones), or add a group by its link.
 */
@Component({
  selector: 'app-facebook-panel',
  standalone: true,
  imports: [
    IconComponent,
    DatePipe,
    FormsModule,
    NgTemplateOutlet,
    LogoLoaderComponent,
    SelectFilterComponent,
  ],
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
  readonly groupProvince = input('');
  readonly groupProvinces = input<string[]>([]);
  readonly noProvince = NO_PROVINCE;
  readonly groupsLoading = input(false);
  readonly groupMessage = input('');
  readonly facebookUrlHistory = input<string[]>([]);

  readonly fbSearchText = model('');
  readonly showScrapeForm = model(false);
  readonly facebookGroupUrl = model('');
  readonly facebookGroupSearchKeyword = model('');
  readonly facebookUrlError = model('');
  readonly facebookViewOption = model<string>('CHRONOLOGICAL');
  readonly facebookFreshnessDays = model<number | null>(20);
  readonly facebookFreshnessError = model('');

  readonly viewOptions = [
    { value: 'CHRONOLOGICAL', label: 'Mới nhất' },
    { value: 'TOP_POSTS', label: 'Nổi bật' },
    { value: 'RECENT_ACTIVITY', label: 'Hoạt động gần đây' },
  ];

  /** Keyword mode: the sort box is locked and the day window does not apply. */
  readonly hasKeyword = computed(() => this.facebookGroupSearchKeyword().trim().length > 0);
  readonly showFreshnessDays = computed(
    () => !this.hasKeyword() && this.facebookViewOption() === 'CHRONOLOGICAL',
  );

  /** Region filter of the group list, as a filter pill; groups without a region have their own choice. */
  readonly provinceOptions = computed<SelectOption[]>(() =>
    this.groupProvinces().length || this.groupProvince()
      ? [
          ...this.groupProvinces().map((province) => ({ value: province, label: province })),
          { value: NO_PROVINCE, label: 'Chưa rõ khu vực' },
        ]
      : [],
  );
  /** The chosen group's "Lấy tin mới" tab is open. */
  readonly fetchMode = computed(() => this.showScrapeForm() && this.canScrape());

  readonly loadGroups = output<number>();
  readonly filterProvince = output<string>();
  readonly selectGroup = output<FacebookGroup>();
  readonly newGroup = output<void>();
  readonly searchSaved = output<void>();
  readonly changeGroup = output<void>();

  showFacebookHistory = false;

  /** Live reading of what the user typed or pasted in the group box. */
  readonly urlStatus = computed(() => {
    const value = this.facebookGroupUrl();
    if (!value.trim()) return { kind: 'empty' as const };
    const canonical = normalizeFacebookUrl(value);
    if (canonical) {
      return { kind: 'ok' as const, canonical, token: facebookGroupToken(canonical) };
    }
    if (isFacebookShareLink(value)) {
      return { kind: 'share' as const, link: extractFacebookLink(value) ?? '' };
    }
    return { kind: 'invalid' as const };
  });

  readonly canPaste = typeof navigator !== 'undefined' && !!navigator.clipboard?.readText;
  readonly urlInvalidMessage = FACEBOOK_URL_ERROR;
  readonly pasteFailed = signal(false);

  async pasteFromClipboard(): Promise<void> {
    this.pasteFailed.set(false);
    try {
      const text = await navigator.clipboard.readText();
      this.facebookGroupUrl.set(text);
      this.facebookUrlError.set('');
      this.showFacebookHistory = false;
    } catch {
      this.pasteFailed.set(true);
    }
  }
  /** True while the user is adding a brand-new group (no saved group selected). */
  readonly newGroupMode = computed(
    () => this.canScrape() && this.showScrapeForm() && !this.selectedGroup(),
  );

  /** Switches a selected group between searching saved jobs and fetching new ones. */
  chooseMode(fetchNew: boolean): void {
    this.showScrapeForm.set(fetchNew && this.canScrape());
  }

  openNewGroup(): void {
    this.newGroup.emit();
  }

  backToCatalog(): void {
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
