import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';
import {
  SearchCriteriaDto,
  Vieclam24hScrapeDto,
  Vieclam24hSearchDto,
  FacebookScrapeDto,
  FacebookSearchDto,
  JobPost,
  JobSearchResponse,
  FacebookGroup,
  RunHistoryResponse,
  RunStatsResponse,
  ScrapedJobsPage,
  UsageResponse,
  OccupationCount,
  JobUserStatus,
  JobUserStatusFilter,
} from '../models/job.model';

/** The optional filters a stored-job search can carry. A key is sent only when it has a value. */
function levelFields(criteria: SearchCriteriaDto): {
  experienceLevels?: string[];
  seniorityLevels?: string[];
  occupations?: string[];
  skills?: string[];
  shifts?: string[];
  salaryMinVnd?: number;
  salaryMaxVnd?: number;
  salaryPeriod?: string;
} {
  const hasSalary = criteria.salaryMinVnd !== undefined || criteria.salaryMaxVnd !== undefined;
  return {
    ...(criteria.experienceLevels?.length ? { experienceLevels: criteria.experienceLevels } : {}),
    ...(criteria.seniorityLevels?.length ? { seniorityLevels: criteria.seniorityLevels } : {}),
    ...(criteria.occupations?.length ? { occupations: criteria.occupations } : {}),
    ...(criteria.skills?.length ? { skills: criteria.skills } : {}),
    ...(criteria.shifts?.length ? { shifts: criteria.shifts } : {}),
    ...(criteria.salaryMinVnd !== undefined ? { salaryMinVnd: criteria.salaryMinVnd } : {}),
    ...(criteria.salaryMaxVnd !== undefined ? { salaryMaxVnd: criteria.salaryMaxVnd } : {}),
    ...(hasSalary && criteria.salaryPeriod ? { salaryPeriod: criteria.salaryPeriod } : {}),
  };
}

/** The stored-job status filter, only present when non-empty. Never sent with a scrape. */
function statusFields(criteria: SearchCriteriaDto): { userStatuses?: JobUserStatusFilter[] } {
  return criteria.userStatuses?.length ? { userStatuses: criteria.userStatuses } : {};
}

@Injectable({
  providedIn: 'root',
})
export class JobService {
  private readonly apiUrl = inject(API_BASE_URL) + 'jobs';
  private readonly http = inject(HttpClient);

  /** The caller's scrape runs per Vietnam-time day, for the usage history page. */
  getUsage(days = 30): Observable<UsageResponse> {
    return this.http.get<UsageResponse>(`${this.apiUrl}/usage`, { params: { days } });
  }

  /** One stored job, for the detail page. */
  getJob(id: string): Observable<JobPost> {
    return this.http.get<JobPost>(`${this.apiUrl}/${encodeURIComponent(id)}`);
  }

  getRunHistory(page = 1): Observable<RunHistoryResponse> {
    return this.http.get<RunHistoryResponse>(`${this.apiUrl}/runs`, { params: { page } });
  }

  getRunStats(days: number): Observable<RunStatsResponse> {
    return this.http.get<RunStatsResponse>(`${this.apiUrl}/runs/stats`, { params: { days } });
  }
  getMyScrapedJobs(page: number, platform: string, keyword: string): Observable<ScrapedJobsPage> {
    return this.http.get<ScrapedJobsPage>(`${this.apiUrl}/my-scraped-jobs`, {
      params: { page, platform, keyword },
    });
  }

  /** The most common occupation labels among a source's stored jobs, for the filter chips. */
  getTopOccupations(
    source: 'all' | 'vieclam24h' | 'facebook',
    includeExpired = false,
    take = 12,
  ): Observable<OccupationCount[]> {
    return this.http.get<OccupationCount[]>(`${this.apiUrl}/occupations`, {
      params: { source, take, includeExpired },
    });
  }

  getGroups(
    page = 1,
    province = '',
  ): Observable<{ groups: FacebookGroup[]; page: number; hasMore: boolean; provinces?: string[] }> {
    const query = province ? `&province=${encodeURIComponent(province)}` : '';
    return this.http.get<{
      groups: FacebookGroup[];
      page: number;
      hasMore: boolean;
      provinces?: string[];
    }>(`${this.apiUrl}/facebook-groups?page=${page}${query}`);
  }

  // --- Dedicated Vieclam24h Endpoints ---
  scrapeVieclam24h(dto: Vieclam24hScrapeDto, key: string): Observable<JobSearchResponse> {
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/scrape/vieclam24h`, dto, {
      headers: { 'Idempotency-Key': key },
    });
  }

  searchVieclam24h(dto: Vieclam24hSearchDto): Observable<JobSearchResponse> {
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/search/vieclam24h`, dto);
  }

  // --- Dedicated Facebook Endpoints ---
  scrapeFacebook(dto: FacebookScrapeDto, key: string): Observable<JobSearchResponse> {
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/scrape/facebook`, dto, {
      headers: { 'Idempotency-Key': key },
    });
  }

  searchFacebook(dto: FacebookSearchDto): Observable<JobSearchResponse> {
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/search/facebook`, dto);
  }

  // --- Unified / Legacy Endpoints (Tự động điều phối theo Source hoặc dùng legacy) ---
  searchJobs(criteria: SearchCriteriaDto): Observable<JobSearchResponse> {
    // Several sources (the "Tất cả" tab) only work on the shared route, which reads them together.
    const source = criteria.sources?.length === 1 ? criteria.sources[0].toLowerCase() : undefined;
    if (source === 'vieclam24h') {
      return this.searchVieclam24h({
        keyword: criteria.keyword,
        location: criteria.location,
        jobType: criteria.jobType,
        page: criteria.page,
        pageSize: criteria.pageSize,
        occupation: criteria.occupation,
        includeExpired: criteria.includeExpired,
        ...levelFields(criteria),
        ...statusFields(criteria),
      });
    }
    if (source === 'facebook') {
      // No group picked = every group, which only the shared search route reads.
      if (!criteria.facebookGroupId) {
        return this.http.post<JobSearchResponse>(`${this.apiUrl}/search`, criteria);
      }
      return this.searchFacebook({
        facebookGroupId: criteria.facebookGroupId,
        keyword: criteria.keyword,
        location: criteria.location,
        page: criteria.page,
        pageSize: criteria.pageSize,
        occupation: criteria.occupation,
        includeExpired: criteria.includeExpired,
        ...levelFields(criteria),
        ...statusFields(criteria),
      });
    }
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/search`, criteria);
  }

  /** Sets the current user's own mark on a job; null clears it. */
  setUserStatus(
    id: string,
    status: JobUserStatus | null,
  ): Observable<{ jobId: string; status: JobUserStatus | null }> {
    return this.http.put<{ jobId: string; status: JobUserStatus | null }>(
      `${this.apiUrl}/${encodeURIComponent(id)}/status`,
      { status },
    );
  }

  scrapeJobs(criteria: SearchCriteriaDto, key: string): Observable<JobSearchResponse> {
    const source = criteria.sources?.[0]?.toLowerCase();
    if (source === 'vieclam24h') {
      return this.scrapeVieclam24h(
        {
          keyword: criteria.keyword,
          province: criteria.province,
          district: criteria.district,
          jobType: criteria.jobType,
          maxJobs: criteria.maxJobs,
          ...levelFields(criteria),
        },
        key,
      );
    }
    if (source === 'facebook') {
      return this.scrapeFacebook(
        {
          facebookGroupId: criteria.facebookGroupId || undefined,
          facebookGroupUrl: criteria.facebookGroupUrl,
          facebookSearchKeyword: criteria.facebookSearchKeyword,
          maxJobs: criteria.maxJobs,
          ...(criteria.facebookViewOption
            ? { facebookViewOption: criteria.facebookViewOption }
            : {}),
          ...(criteria.facebookFreshnessDays != null
            ? { facebookFreshnessDays: criteria.facebookFreshnessDays }
            : {}),
          ...levelFields(criteria),
        },
        key,
      );
    }
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/scrape`, criteria, {
      headers: { 'Idempotency-Key': key },
    });
  }

  retryProcessing(id: string): Observable<JobSearchResponse> {
    return this.http.post<JobSearchResponse>(
      `${this.apiUrl}/scrape/${encodeURIComponent(id)}/retry`,
      {},
      {},
    );
  }

  getSearchStatus(requestId: string): Observable<JobSearchResponse> {
    return this.http.get<JobSearchResponse>(
      `${this.apiUrl}/search/${encodeURIComponent(requestId)}`,
    );
  }
}
