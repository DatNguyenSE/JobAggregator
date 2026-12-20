import { Injectable, OnDestroy, inject, isDevMode } from '@angular/core';
import { Subscription } from 'rxjs';
import { FacebookGroup, JobPost, JobSearchResponse, SearchCriteriaDto } from '../models/job.model';
import { JobService } from './job.service';
import { JobWorkspaceFacade } from './job-workspace.facade';

export type ScraperTab = 'vieclam24h' | 'facebook';

/** Giá trị gửi lên API để lọc các nhóm chưa xác định được khu vực. */
export const NO_PROVINCE = '__none__';

export interface JobSessionCallbacks {
  onStateChange?: () => void;
  onScrapeResponse?: () => void;
  getFacebookGroupUrl?: () => string;
}

/** Component-scoped state & orchestration shared between user and admin job workspaces. */
@Injectable()
export class JobSearchSession implements OnDestroy {
  private readonly jobService = inject(JobService);
  private readonly facade = inject(JobWorkspaceFacade);
  private readonly eventsSub: Subscription;
  private groupsSubscription?: Subscription;
  private destroyed = false;
  private callbacks: JobSessionCallbacks = {};

  activeTab: ScraperTab = 'vieclam24h';
  groups: FacebookGroup[] = [];
  selectedGroup?: FacebookGroup;
  groupPage = 1;
  groupsHaveMore = false;
  groupProvince = '';
  groupProvinces: string[] = [];
  groupsLoading = false;
  groupMessage = '';

  page = 1;
  hasMore = false;
  hasSearched = false;
  runStatus = '';
  /** Latest status response, used for the scrape progress card. */
  lastResponse: JobSearchResponse | null = null;

  jobs: JobPost[] = [];
  /** 'scrape' shows only the jobs found by the current run; 'search' shows stored jobs. */
  resultMode: 'search' | 'scrape' = 'search';
  /** Jobs the current scrape found, in the order they were found. */
  runJobs: JobPost[] = [];
  isLoading = false;
  message = '';
  messageIsError = false;
  expandedJobIds = new Set<string>();
  newScrapedJobIds = new Set<string>();

  private knownOldJobIds = new Set<string>();
  private isFirstResponseOfScrape = false;

  constructor() {
    this.eventsSub = this.facade.events.subscribe((event) => {
      if (this.destroyed) return;
      if (event.kind === 'error') {
        if (event.terminal) this.isLoading = false;
        this.message = isDevMode()
          ? event.message
          : 'Chưa xử lý được yêu cầu lúc này. Bạn thử lại sau nhé.';
        this.messageIsError = isDevMode();
      } else {
        if (event.scraped && event.response.facebookGroupId) {
          const url = this.callbacks.getFacebookGroupUrl?.() ?? '';
          this.selectedGroup = {
            id: event.response.facebookGroupId,
            name: this.selectedGroup?.name ?? url,
            canonicalUrl: url,
            jobCount: 0,
          };
        }
        this.applyResponse(event.response);
        if (event.scraped) {
          this.callbacks.onScrapeResponse?.();
        }
      }
      this.callbacks.onStateChange?.();
    });
  }

  configure(callbacks: JobSessionCallbacks): void {
    this.callbacks = callbacks;
  }

  setTab(tab: ScraperTab): void {
    this.cancelView();
    this.activeTab = tab;
    this.jobs = [];
    this.message = '';
    this.messageIsError = false;
    this.hasSearched = false;
    this.page = 1;
    this.hasMore = false;
    if (tab === 'facebook') {
      this.loadGroups();
    }
  }

  cancelView(): void {
    this.facade.cancel();
    this.isLoading = false;
    this.runStatus = '';
    this.lastResponse = null;
    this.resultMode = 'search';
    this.runJobs = [];
  }

  filterGroupsByProvince(province: string): void {
    this.groupProvince = province;
    this.loadGroups(1);
  }

  loadGroups(page = 1): void {
    this.groupsLoading = true;
    this.groupMessage = '';
    this.groupsSubscription?.unsubscribe();
    this.groupsSubscription = this.jobService.getGroups(page, this.groupProvince).subscribe({
      next: (result) => {
        if (this.destroyed) return;
        this.groups = result.groups;
        this.groupProvinces = result.provinces ?? [];
        if (
          this.groupProvince &&
          !this.groupProvinces.includes(this.groupProvince) &&
          this.groupProvince !== NO_PROVINCE
        ) {
          this.groupProvince = '';
        }
        this.groupPage = result.page;
        this.groupsHaveMore = result.hasMore;
        this.groupsLoading = false;
        this.callbacks.onStateChange?.();
      },
      error: (error: unknown) => {
        if (this.destroyed) return;
        this.groupsLoading = false;
        this.groupMessage =
          error instanceof Error
            ? error.message
            : 'Không thể tải danh sách nhóm. Vui lòng thử lại.';
        this.callbacks.onStateChange?.();
      },
    });
  }

  selectGroup(group: FacebookGroup): void {
    this.cancelView();
    this.selectedGroup = group;
  }

  clearSelectedGroup(): void {
    this.cancelView();
    this.selectedGroup = undefined;
    this.jobs = [];
    this.message = '';
    this.messageIsError = false;
  }

  dispatch(input: SearchCriteriaDto, scrape: boolean, page = 1): void {
    input.Page = page;
    input.PageSize = 20;
    this.page = page;
    this.hasSearched = true;
    this.jobs = [];
    this.runJobs = [];
    this.resultMode = scrape ? 'scrape' : 'search';
    this.expandedJobIds.clear();
    this.lastResponse = null;
    this.isLoading = true;
    this.messageIsError = false;

    if (scrape) {
      this.knownOldJobIds.clear();
      this.newScrapedJobIds.clear();
      this.isFirstResponseOfScrape = true;
    } else {
      this.newScrapedJobIds.clear();
    }

    this.message = scrape ? 'Đang gửi yêu cầu cào...' : 'Đang tìm trong dữ liệu đã lưu...';
    this.facade.execute(input, scrape);
  }

  retryProcessing(): void {
    if (this.isLoading || !['partial', 'failed'].includes(this.runStatus)) return;
    this.isLoading = true;
    this.facade.retry();
  }

  toggleJob(id: string): void {
    if (this.expandedJobIds.has(id)) this.expandedJobIds.delete(id);
    else this.expandedJobIds.add(id);
  }

  expandAll(): void {
    for (const job of this.resultMode === 'scrape' ? this.runJobs : this.jobs) {
      this.expandedJobIds.add(job.id);
    }
  }

  collapseAll(): void {
    this.expandedJobIds.clear();
  }

  /**
   * Technical failure text is for developers. In production a failed or partial run shows no red
   * alert: the progress card already summarises matches and rejections, otherwise a short neutral note.
   */
  private setResponseMessage(response: JobSearchResponse, text: string): void {
    const failed = response.status === 'failed' || response.status === 'partial';
    if (!failed || isDevMode()) {
      this.message = text;
      this.messageIsError = failed;
      return;
    }
    const hasSummary =
      !!response.stopReason && typeof response.matchedCount === 'number' && !!response.targetCount;
    this.message = hasSummary ? '' : 'Lần lấy tin này chưa hoàn tất. Bạn thử lại sau nhé.';
    this.messageIsError = false;
  }

  private applyResponse(response: JobSearchResponse): void {
    if (this.resultMode === 'scrape') {
      // A scrape shows only what this run found, appended in the order the worker found it.
      const found = new Map<string, JobPost>();
      for (const job of response.runJobs ?? []) found.set(job.id, job);
      this.runJobs = [...found.values()];
      this.jobs = [];
      this.hasMore = false;
      this.page = 1;
      this.runStatus = response.status;
      this.lastResponse = response;
      this.isLoading = response.isScraping;
      this.setResponseMessage(
        response,
        response.message || (this.isLoading ? 'Đang cào và xử lý dữ liệu...' : ''),
      );
      if (!this.isLoading && response.requestId && this.activeTab === 'facebook') {
        this.loadGroups(this.groupPage);
      }
      return;
    }
    const unique = new Map<string, JobPost>();
    for (const job of response.jobs ?? []) {
      const id = `${job.platform}:${job.externalId || job.id}`;
      unique.set(id, job);

      if (this.isLoading) {
        if (this.isFirstResponseOfScrape) {
          this.knownOldJobIds.add(id);
        } else if (!this.knownOldJobIds.has(id)) {
          this.newScrapedJobIds.add(id);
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
    this.lastResponse = response;
    this.isLoading = response.isScraping;
    this.setResponseMessage(
      response,
      response.message ||
        (this.isLoading
          ? 'Đang cào và xử lý dữ liệu...'
          : this.jobs.length
            ? ''
            : 'Chưa có tin phù hợp trong dữ liệu đã lưu.'),
    );
    if (!this.isLoading && response.requestId && this.activeTab === 'facebook') {
      this.loadGroups(this.groupPage);
    }
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.eventsSub.unsubscribe();
    this.groupsSubscription?.unsubscribe();
  }
}
