import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

import { API_BASE_URL } from '../../../core/config/api.config';
import {
  SearchCriteriaDto,
  JobSearchResponse,
  FacebookGroup,
  RunHistoryResponse,
} from '../models/job.model';
@Injectable({
  providedIn: 'root',
})
export class JobService {
  private readonly apiUrl = inject(API_BASE_URL) + 'jobs';

  private readonly http = inject(HttpClient);

  getRunHistory(page = 1): Observable<RunHistoryResponse> {
    return this.http.get<RunHistoryResponse>(`${this.apiUrl}/runs`, { params: { page } });
  }

  searchJobs(criteria: SearchCriteriaDto): Observable<JobSearchResponse> {
    // Read stored jobs only. Crawling is a separate explicit operation.
    return this.http.post<JobSearchResponse>(`${this.apiUrl}/search`, criteria);
  }

  getGroups(page = 1): Observable<{ groups: FacebookGroup[]; page: number; hasMore: boolean }> {
    return this.http.get<{ groups: FacebookGroup[]; page: number; hasMore: boolean }>(
      `${this.apiUrl}/facebook-groups?page=${page}`,
    );
  }

  scrapeJobs(criteria: SearchCriteriaDto, key: string): Observable<JobSearchResponse> {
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
    // GET chi doc trang thai/ket qua da luu, khong khoi dong them mot lan cao.
    return this.http.get<JobSearchResponse>(
      `${this.apiUrl}/search/${encodeURIComponent(requestId)}`,
    );
  }
}
