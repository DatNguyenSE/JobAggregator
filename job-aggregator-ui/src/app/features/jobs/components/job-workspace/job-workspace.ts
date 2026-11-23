import { DestroyRef } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { JobWorkspaceFacade } from '../../services/job-workspace.facade';
import { inject, Input } from '@angular/core';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { Component, OnInit, OnDestroy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { JobService } from '../../services/job.service';
import {
  JobPost,
  SearchCriteriaDto,
  JobSearchResponse,
  FacebookGroup,
} from '../../models/job.model';
import { LOCATIONS } from '../../data/locations';

type ScraperTab = 'vieclam24h' | 'facebook';

@Component({
  selector: 'app-job-workspace',
  providers: [JobWorkspaceFacade],
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './job-workspace.html',
  styleUrls: ['./job-workspace.scss'],
})
export class JobWorkspaceComponent implements OnInit, OnDestroy {
  @Input() adminWorkspace = false;
  // ── Tab state ──────────────────────────────────────────────────────────
  activeTab: ScraperTab = 'vieclam24h';
  groups: FacebookGroup[] = [];
  selectedGroup?: FacebookGroup;
  groupPage = 1;
  groupsHaveMore = false;
  groupsLoading = false;
  groupMessage = '';
  fbSearchText = '';
  showScrapeForm = false;
  page = 1;
  hasMore = false;
  hasSearched = false;
  readonly auth = inject(AuthService);
  get isAdmin(): boolean {
    return this.adminWorkspace || this.auth.isAdmin();
  }
  get canScrape(): boolean {
    return (
      this.isAdmin ||
      this.auth.isAdmin() ||
      this.auth.user()?.canScrape === true
    );
  }
  get postLimit(): number {
    return (this.isAdmin || this.auth.isAdmin()) ? 500 : (this.auth.user()?.limits?.postsPerRun ?? 20);
  }
  get dailyLimits() {
    return this.auth.user()?.limits;
  }
  get isPro(): boolean {
    return this.auth.user()?.plan === 'Pro' || this.auth.isAdmin();
  }
  runStatus = '';

  // ── Vieclam24h params ─────────────────────────────────────────────────
  vl24Keyword = '';
  vl24JobType = '';
  selectedProvince = '';
  selectedDistrict = '';
  provinces = LOCATIONS;
  districts: string[] = [];

  // ── Facebook params ───────────────────────────────────────────────────

  facebookGroupUrl = 'https://www.facebook.com/groups/sinhvientimvieclamthem/';
  facebookGroupSearchKeyword = '';
  facebookUrlHistory: string[] = [];
  showFacebookHistory = false;
  facebookUrlError = '';
  private readonly facebookHistoryKey = 'job-aggregator.facebook-group-urls';

  // ── Shared params ─────────────────────────────────────────────────────
  maxJobs = 10;

  // ── Runtime state ─────────────────────────────────────────────────────
  jobs: JobPost[] = [];
  isLoading = false;
  message = '';
  messageIsError = false;
  expandedJobIds = new Set<string>();
  
  newScrapedJobIds = new Set<string>();
  private knownOldJobIds = new Set<string>();
  private isFirstResponseOfScrape = false;
  
  private destroyed = false;
  private readonly facade = inject(JobWorkspaceFacade);
  private readonly destroyRef = inject(DestroyRef);
  private groupsSubscription?: Subscription;

  constructor(
    private jobService: JobService,
    private cdr: ChangeDetectorRef,
  ) {}

  ngOnInit(): void {
    this.facade.events.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((event) => {
      if (event.kind === 'error') {
        if (event.terminal) this.isLoading = false;
        this.message = event.message;
        this.messageIsError = true;
      } else {
        if (event.scraped && event.response.facebookGroupId)
          this.selectedGroup = {
            id: event.response.facebookGroupId,
            name: this.selectedGroup?.name ?? this.facebookGroupUrl,
            canonicalUrl: this.facebookGroupUrl,
            jobCount: 0,
          };
        this.applyResponse(event.response);
        if (event.scraped && !this.auth.isAdmin())
          void this.auth.restore().catch(() => {
            /* Interceptor handles session errors; preserve crawl progress. */
          });
      }
      this.cdr.markForCheck();
    });
    this.loadFacebookHistory(); /* Use authenticated polling until WebSocket auth is implemented. */
    // Tự động tải danh sách việc làm đã lưu sẵn từ backend database
    this.searchJobs();
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.groupsSubscription?.unsubscribe();
  }

  setTab(tab: ScraperTab): void {
    this.cancelView();
    this.activeTab = tab;
    this.jobs = [];
    this.message = '';
    this.hasSearched = false;
    this.showScrapeForm = false;
    this.page = 1;
    this.hasMore = false;
    if (tab === 'facebook') this.loadGroups();
  }

  private cancelView(): void {
    this.facade.cancel();
    this.isLoading = false;
    this.runStatus = '';
  }

  loadGroups(page = 1): void {
    this.groupsLoading = true;
    this.groupMessage = '';
    this.groupsSubscription?.unsubscribe();
    this.groupsSubscription = this.jobService.getGroups(page).subscribe({
      next: (result) => {
        if (this.destroyed) return;
        this.groups = result.groups;
        this.groupPage = result.page;
        this.groupsHaveMore = result.hasMore;
        this.groupsLoading = false;
        this.cdr.markForCheck();
      },
      error: (error: unknown) => {
        if (this.destroyed) return;
        this.groupsLoading = false;
        this.groupMessage =
          error instanceof Error
            ? error.message
            : 'Không thể tải danh sách nhóm. Vui lòng thử lại.';
        this.cdr.markForCheck();
      },
    });
  }

  selectGroup(group: FacebookGroup): void {
    this.cancelView();
    this.selectedGroup = group;
    this.facebookGroupUrl = group.canonicalUrl;
    this.facebookGroupSearchKeyword = '';
    this.fbSearchText = '';
    this.showScrapeForm = false;
    this.searchJobs();
  }

  newGroup(): void {
    this.cancelView();
    this.selectedGroup = undefined;
    this.facebookGroupSearchKeyword = '';
    this.showScrapeForm = true;
    this.jobs = [];
    this.message = '';
  }

  changePage(delta: number): void {
    this.searchJobs(Math.max(1, this.page + delta));
  }
  startScrape(): void {
    if (!this.canScrape || this.isLoading) return;
    const keyword = this.activeTab === 'facebook' ? this.facebookScrapeKeyword : '';
    this.submit(1, true, keyword || undefined);
  }
  searchJobs(page = 1): void {
    this.submit(page, false);
  }

  onProvinceChange(): void {
    this.selectedDistrict = '';
    this.districts =
      this.provinces.find((p) => p.province === this.selectedProvince)?.districts ?? [];
  }

  // ── Facebook URL helpers ──────────────────────────────────────────────
  get facebookScrapeKeyword(): string {
    return this.facebookGroupSearchKeyword.trim();
  }

  get facebookGroupSearchUrl(): string | null {
    const groupUrl = this.normalizeFacebookUrl(this.facebookGroupUrl);
    const keyword = this.facebookScrapeKeyword;
    return groupUrl && keyword ? groupUrl + 'search/?q=' + encodeURIComponent(keyword) : null;
  }

  private normalizeFacebookUrl(value: string): string | null {
    try {
      const url = new URL(value.trim());
      if (
        url.protocol !== 'https:' ||
        url.port ||
        url.username ||
        url.password ||
        !['facebook.com', 'www.facebook.com', 'm.facebook.com'].includes(url.hostname) ||
        !/^\/groups\/[A-Za-z0-9._-]+\/?$/.test(url.pathname)
      )
        return null;
      return 'https://www.facebook.com' + url.pathname.replace(/\/$/, '') + '/';
    } catch {
      return null;
    }
  }

  private loadFacebookHistory(): void {
    try {
      const saved: unknown = JSON.parse(localStorage.getItem(this.facebookHistoryKey) ?? '[]');
      if (Array.isArray(saved)) {
        this.facebookUrlHistory = [
          ...new Set(
            saved
              .filter((url): url is string => typeof url === 'string')
              .map((url) => this.normalizeFacebookUrl(url))
              .filter((url): url is string => url !== null),
          ),
        ].slice(0, 10);
        this.facebookGroupUrl = this.facebookUrlHistory[0] ?? this.facebookGroupUrl;
      }
    } catch {
      /* Storage may be disabled or contain invalid JSON. */
    }
  }

  selectFacebookUrl(url: string): void {
    this.facebookGroupUrl = url;
    this.facebookUrlError = '';
    this.showFacebookHistory = false;
  }

  closeFacebookHistory(event: FocusEvent): void {
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null))
      this.showFacebookHistory = false;
  }

  private rememberFacebookUrl(url: string): void {
    this.facebookUrlHistory = [
      url,
      ...this.facebookUrlHistory.filter((item) => item !== url),
    ].slice(0, 10);
    try {
      localStorage.setItem(this.facebookHistoryKey, JSON.stringify(this.facebookUrlHistory));
    } catch {
      /* Search still works when browser storage is unavailable. */
    }
  }

  // ── Search ─────────────────────────────────────────────────────────────
  private submit(page: number, scrape: boolean, facebookSearchKeyword?: string): void {
    let input: SearchCriteriaDto;
    this.messageIsError = false;

    if (this.activeTab === 'facebook') {
      input = {
        Keyword: '',
        FacebookGroupId: this.selectedGroup?.id,
        Location: '',
        JobType: '',
        Sources: ['facebook'],
        MaxJobs: Math.min(this.postLimit, Math.max(1, this.maxJobs)),
      };
      if (scrape) {
        const facebookUrl = this.normalizeFacebookUrl(this.facebookGroupUrl);
        this.facebookUrlError = '';
        if (!facebookUrl) {
          this.facebookUrlError =
            'Nhập URL nhóm Facebook hợp lệ, ví dụ https://www.facebook.com/groups/ten-nhom/';
          return;
        }
        input.FacebookGroupUrl = facebookUrl;
        input.FacebookSearchKeyword = facebookSearchKeyword;
        this.facebookGroupUrl = facebookUrl;
        this.rememberFacebookUrl(facebookUrl);
        this.showFacebookHistory = false;
        this.fbSearchText = facebookSearchKeyword ?? '';
      } else {
        if (!this.selectedGroup) {
          this.message = 'Chọn nhóm để xem tin đã lưu.';
          return;
        }
        input.Keyword = this.fbSearchText.trim();
      }
    } else {
      if (!this.vl24Keyword.trim() && scrape) {
        this.message = 'Vui lòng nhập từ khóa tìm kiếm khi cào mới.';
        this.messageIsError = true;
        return;
      }
      input = {
        Keyword: this.vl24Keyword.trim(),
        Location: this.selectedDistrict
          ? `${this.selectedDistrict}, ${this.selectedProvince}`
          : this.selectedProvince,
        JobType: this.vl24JobType,
        Sources: ['vieclam24h'],
        MaxJobs: Math.min(this.postLimit, Math.max(1, this.maxJobs)),
        Province: this.selectedProvince,
        District: this.selectedDistrict,
      };
    }

    input.Page = page;
    input.PageSize = 20;
    this.page = page;
    this.hasSearched = true;
    this.jobs = [];
    this.expandedJobIds.clear();
    this.isLoading = true;
    
    if (scrape) {
      this.knownOldJobIds.clear();
      this.newScrapedJobIds.clear();
      this.isFirstResponseOfScrape = true;
    } else {
      this.newScrapedJobIds.clear(); // Reset on normal search
    }
    
    this.message = scrape ? 'Đang gửi yêu cầu cào...' : 'Đang tìm trong dữ liệu đã lưu...';
    this.facade.execute(input, scrape);
  }

  private applyResponse(response: JobSearchResponse): void {
    const unique = new Map<string, JobPost>();
    for (const job of response.jobs ?? []) {
      const id = `${job.platform}:${job.externalId || job.id}`;
      unique.set(id, job);
      
      if (this.isLoading) {
        if (this.isFirstResponseOfScrape) {
          this.knownOldJobIds.add(id);
        } else {
          if (!this.knownOldJobIds.has(id)) {
            this.newScrapedJobIds.add(id);
          }
        }
      }
    }
    
    if (this.isFirstResponseOfScrape) {
      this.isFirstResponseOfScrape = false;
    }
    
    this.jobs = [...unique.values()];
    this.page = response.page ?? 1;
    this.hasMore = response.hasMore ?? false;
    this.runStatus = response.status;
    this.messageIsError = response.status === 'failed' || response.status === 'partial';
    this.isLoading = response.isScraping;
    this.message =
      response.message ||
      (this.isLoading
        ? 'Đang cào và xử lý dữ liệu...'
        : this.jobs.length
          ? ''
          : 'Chưa có tin phù hợp trong dữ liệu đã lưu.');
    if (!this.isLoading && response.requestId && this.activeTab === 'facebook')
      this.loadGroups(this.groupPage);
    this.cdr.markForCheck();
  }

  retryProcessing(): void {
    if (!this.canScrape || this.isLoading || !['partial', 'failed'].includes(this.runStatus))
      return;
    this.isLoading = true;
    this.facade.retry();
  }

  toggleJob(id: string): void {
    if (this.expandedJobIds.has(id)) this.expandedJobIds.delete(id);
    else this.expandedJobIds.add(id);
  }

  expandAll(): void {
    for (const job of this.jobs) {
      this.expandedJobIds.add(job.id);
    }
  }

  collapseAll(): void {
    this.expandedJobIds.clear();
  }

}
