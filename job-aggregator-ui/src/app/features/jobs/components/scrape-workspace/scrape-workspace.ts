import { ChangeDetectorRef, Component, Input, OnInit, inject } from '@angular/core';
import { AuthService } from '../../../../core/auth/services/auth.service';
import {
  EXPERIENCE_LEVEL_LABELS,
  ExperienceLevel,
  FacebookGroup,
  JobPost,
  SENIORITY_LEVEL_LABELS,
  SearchCriteriaDto,
  SeniorityLevel,
} from '../../models/job.model';
import {
  FACEBOOK_SHARE_LINK_ERROR,
  FACEBOOK_URL_ERROR,
  isFacebookShareLink,
  loadFacebookUrlHistory,
  normalizeFacebookUrl,
  rememberFacebookUrl,
} from '../../services/facebook-url';
import { JobSearchSession, ScraperTab } from '../../services/job-search-session.service';
import { JobWorkspaceFacade } from '../../services/job-workspace.facade';
import { FacebookPanelComponent } from '../facebook-panel/facebook-panel';
import { JobResultsSectionComponent } from '../job-results-section/job-results-section';
import { ScrapeLimitControlsComponent } from '../scrape-limit-controls/scrape-limit-controls';
import { Vieclam24hPanelComponent } from '../vieclam24h-panel/vieclam24h-panel';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { RangeFilterComponent } from '../../../../shared/components/range-filter/range-filter';

/**
 * Container: owns the search/scrape form state and wires the presentational
 * panels to JobSearchSession (results, polling and group catalog state).
 */
@Component({
  selector: 'app-scrape-workspace',
  providers: [JobWorkspaceFacade, JobSearchSession],
  standalone: true,
  imports: [
    IconComponent,
    RangeFilterComponent,
    FacebookPanelComponent,
    Vieclam24hPanelComponent,
    ScrapeLimitControlsComponent,
    JobResultsSectionComponent,
  ],
  templateUrl: './scrape-workspace.html',
  styleUrl: './scrape-workspace.scss',
})
export class ScrapeWorkspaceComponent implements OnInit {
  @Input() adminWorkspace = false;
  /** The source this page shows. Set once from the route; the sidebar chooses between sources. */
  @Input() set source(value: ScraperTab | null | undefined) {
    if (value) this.session.setTab(value);
  }

  readonly auth = inject(AuthService);
  readonly session = inject(JobSearchSession);
  private readonly cdr = inject(ChangeDetectorRef);

  // ── Form state ────────────────────────────────────────────────────────
  maxJobs = 10;
  vl24Keyword = '';
  vl24JobType = '';
  selectedProvince = '';
  selectedDistrict = '';
  fbSearchText = '';
  showScrapeForm = false;
  facebookGroupUrl = '';
  facebookGroupSearchKeyword = '';
  facebookUrlError = '';
  facebookViewOption = 'CHRONOLOGICAL';
  facebookFreshnessDays: number | null = 20;
  facebookFreshnessError = '';
  facebookUrlHistory: string[] = loadFacebookUrlHistory();
  experienceLevels: string[] = [];
  seniorityLevels: string[] = [];
  readonly experienceOptions = (Object.keys(EXPERIENCE_LEVEL_LABELS) as ExperienceLevel[]).map(
    (value) => ({ value, label: EXPERIENCE_LEVEL_LABELS[value] }),
  );
  readonly seniorityOptions = (Object.keys(SENIORITY_LEVEL_LABELS) as SeniorityLevel[]).map(
    (value) => ({ value, label: SENIORITY_LEVEL_LABELS[value] }),
  );

  constructor() {
    this.session.configure({
      onStateChange: () => this.cdr.markForCheck(),
      getFacebookGroupUrl: () => this.facebookGroupUrl,
      onScrapeResponse: () => {
        if (!this.auth.isAdmin())
          void this.auth.restore().catch(() => {
            /* Interceptor handles session errors; preserve crawl progress. */
          });
      },
    });
  }

  // ── Permissions and limits ────────────────────────────────────────────
  get isAdmin(): boolean {
    return this.adminWorkspace || this.auth.isAdmin();
  }
  get canScrape(): boolean {
    return this.isAdmin || this.auth.user()?.canScrape === true;
  }
  get postLimit(): number {
    return this.isAdmin ? 500 : (this.auth.user()?.limits?.postsPerRun ?? 20);
  }
  get showScrapeControls(): boolean {
    return this.canScrape && (this.activeTab === 'vieclam24h' || this.showScrapeForm);
  }
  /** Experience and seniority apply once there is something to search or fetch: a source, a group or a new group. */
  get showLevelFilters(): boolean {
    return this.activeTab !== 'facebook' || !!this.session.selectedGroup || this.showScrapeForm;
  }
  /** A Pro account that may not scrape: an administrator has paused new runs for the plan. */
  get scrapingPaused(): boolean {
    return !this.canScrape && this.auth.user()?.plan === 'Pro';
  }

  /**
   * What one run may take, how many jobs of the source are left today, and on Facebook how many new groups. Empty
   * for viewers, except a Pro account is told why it cannot scrape right now.
   */
  get quotaText(): string {
    if (this.scrapingPaused)
      return 'Việc lấy tin mới đang tạm tắt. Bạn vẫn tìm được trong tin đã lưu.';
    if (!this.canScrape) return '';
    const perRun = `tối đa ${this.postLimit} tin mỗi lượt`;
    const limits = this.auth.user()?.limits;
    const facebook = this.activeTab === 'facebook';
    if (this.isAdmin || !limits || (!facebook && this.activeTab !== 'vieclam24h')) {
      return perRun.charAt(0).toUpperCase() + perRun.slice(1);
    }
    const jobLimit = facebook ? limits.facebookJobsPerDay : limits.vieclam24hJobsPerDay;
    const jobsUsed = facebook ? limits.facebookJobsUsed : limits.vieclam24hJobsUsed;
    const jobs = `${Math.max(0, jobLimit - jobsUsed)}/${jobLimit} tin`;
    if (!facebook) return `Hôm nay còn ${jobs} · ${perRun}`;
    const left = Math.max(0, limits.facebookGroupLimit - limits.groupsUsed);
    return `Hôm nay còn ${left}/${limits.facebookGroupLimit} nhóm, ${jobs} · ${perRun}`;
  }
  get showRetry(): boolean {
    // The server decides: raw data still kept, retries left, and a failed or partial run.
    return this.canScrape && this.session.lastResponse?.canRetry === true;
  }
  get facebookScrapeKeyword(): string {
    return this.facebookGroupSearchKeyword.trim();
  }

  // ── What the results area shows ───────────────────────────────────────
  /** On the "Lấy tin mới" tab of a Facebook group only the current run's jobs are listed. */
  get resultMode(): 'search' | 'scrape' {
    if (this.activeTab === 'facebook' && this.showScrapeForm) return 'scrape';
    return this.session.resultMode;
  }
  get resultsSearched(): boolean {
    return this.resultMode === 'scrape'
      ? this.session.resultMode === 'scrape' && this.session.hasSearched
      : this.session.hasSearched;
  }
  /** Message and progress belong to the current mode; stored-search leftovers are hidden in scrape mode. */
  get resultMessage(): string {
    return this.resultMode === this.session.resultMode ? this.session.message : '';
  }
  get resultProgress() {
    return this.resultMode === 'scrape' && this.session.resultMode === 'scrape'
      ? this.session.lastResponse
      : this.resultMode === 'search'
        ? this.session.lastResponse
        : null;
  }
  get resultTarget(): number {
    return this.session.lastResponse?.targetCount || this.clampedMaxJobs();
  }

  viewSavedJobs(): void {
    if (this.activeTab === 'facebook') this.showScrapeForm = false;
    this.searchJobs();
  }

  // ── Session read-through (template and tests) ─────────────────────────
  get activeTab(): ScraperTab {
    return this.session.activeTab;
  }
  get jobs(): JobPost[] {
    return this.session.jobs;
  }
  get message(): string {
    return this.session.message;
  }

  ngOnInit(): void {
    // Show the saved catalog immediately. Facebook waits for a group to be chosen.
    if (this.activeTab === 'vieclam24h') this.searchJobs();
  }

  // ── Actions ───────────────────────────────────────────────────────────
  setTab(tab: ScraperTab): void {
    this.showScrapeForm = false;
    this.session.setTab(tab);
  }

  loadGroups(page = 1): void {
    this.session.loadGroups(page);
  }

  selectGroup(group: FacebookGroup): void {
    this.session.selectGroup(group);
    this.facebookGroupUrl = group.canonicalUrl;
    this.facebookGroupSearchKeyword = '';
    this.fbSearchText = '';
    this.resetLevelFilters();
    this.showScrapeForm = false;
    this.searchJobs();
  }

  changeGroup(): void {
    this.session.clearSelectedGroup();
    this.facebookGroupUrl = '';
    this.facebookGroupSearchKeyword = '';
    this.fbSearchText = '';
    this.resetLevelFilters();
    this.showScrapeForm = false;
  }

  newGroup(): void {
    this.session.clearSelectedGroup();
    this.facebookGroupUrl = '';
    this.facebookGroupSearchKeyword = '';
    this.facebookUrlError = '';
    this.fbSearchText = '';
    this.resetLevelFilters();
    this.showScrapeForm = true;
  }

  changePage(delta: number): void {
    this.searchJobs(Math.max(1, this.session.page + delta));
  }

  searchJobs(page = 1): void {
    this.submit(page, false);
  }

  startScrape(): void {
    if (!this.canScrape || this.session.isLoading) return;
    const keyword = this.activeTab === 'facebook' ? this.facebookScrapeKeyword : '';
    this.submit(1, true, keyword || undefined);
  }

  retryProcessing(): void {
    if (!this.canScrape) return;
    this.session.retryProcessing();
  }

  // ── Criteria building ─────────────────────────────────────────────────
  private submit(page: number, scrape: boolean, facebookSearchKeyword?: string): void {
    const input =
      this.activeTab === 'facebook'
        ? this.buildFacebookCriteria(scrape, facebookSearchKeyword)
        : this.buildVieclam24hCriteria(scrape);
    if (input) this.session.dispatch(input, scrape, page);
  }

  private buildVieclam24hCriteria(scrape: boolean): SearchCriteriaDto | null {
    if (scrape && !this.vl24Keyword.trim()) {
      this.session.message = 'Nhập từ khoá trước khi lấy tin mới, ví dụ “kế toán”.';
      this.session.messageIsError = true;
      return null;
    }
    return {
      keyword: this.vl24Keyword.trim(),
      location: this.selectedDistrict
        ? `${this.selectedDistrict}, ${this.selectedProvince}`
        : this.selectedProvince,
      jobType: this.vl24JobType,
      sources: ['vieclam24h'],
      maxJobs: this.clampedMaxJobs(),
      province: this.selectedProvince,
      district: this.selectedDistrict,
      experienceLevels: [...this.experienceLevels],
      seniorityLevels: [...this.seniorityLevels],
    };
  }

  private buildFacebookCriteria(
    scrape: boolean,
    facebookSearchKeyword?: string,
  ): SearchCriteriaDto | null {
    const input: SearchCriteriaDto = {
      keyword: '',
      facebookGroupId: this.session.selectedGroup?.id,
      location: '',
      jobType: '',
      sources: ['facebook'],
      maxJobs: this.clampedMaxJobs(),
      experienceLevels: [...this.experienceLevels],
      seniorityLevels: [...this.seniorityLevels],
    };
    if (!scrape) {
      if (!this.session.selectedGroup) {
        this.session.message = 'Chọn nhóm để xem tin đã lưu.';
        this.session.messageIsError = false;
        return null;
      }
      input.keyword = this.fbSearchText.trim();
      return input;
    }
    const facebookUrl = normalizeFacebookUrl(this.facebookGroupUrl);
    this.facebookUrlError = '';
    if (!facebookUrl) {
      this.facebookUrlError = isFacebookShareLink(this.facebookGroupUrl)
        ? FACEBOOK_SHARE_LINK_ERROR
        : FACEBOOK_URL_ERROR;
      return null;
    }
    // Keyword mode: Facebook orders by relevance, so no sort order or day window is sent.
    // Feed mode: send the chosen order; the day window only applies to "newest first".
    this.facebookFreshnessError = '';
    if (!facebookSearchKeyword) {
      input.facebookViewOption = this.facebookViewOption;
      if (this.facebookViewOption === 'CHRONOLOGICAL') {
        const days = this.facebookFreshnessDays;
        if (typeof days !== 'number' || !Number.isInteger(days) || days < 1 || days > 90) {
          this.facebookFreshnessError = 'Số ngày phải là số nguyên từ 1 đến 90.';
          return null;
        }
        input.facebookFreshnessDays = days;
      }
    }
    input.facebookGroupUrl = facebookUrl;
    input.facebookSearchKeyword = facebookSearchKeyword;
    this.facebookGroupUrl = facebookUrl;
    this.facebookUrlHistory = rememberFacebookUrl(this.facebookUrlHistory, facebookUrl);
    this.fbSearchText = facebookSearchKeyword ?? '';
    return input;
  }

  private resetLevelFilters(): void {
    this.experienceLevels = [];
    this.seniorityLevels = [];
  }

  private clampedMaxJobs(): number {
    return Math.min(this.postLimit, Math.max(1, this.maxJobs));
  }
}
