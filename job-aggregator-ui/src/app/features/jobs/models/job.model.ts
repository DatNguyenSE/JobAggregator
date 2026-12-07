export interface ScrapedJobItem {
  id: string;
  title: string;
  platform: string;
  groupName: string | null;
  employerName: string | null;
  employerLogoUrl?: string | null;
  location: string | null;
  salaryInfo: string | null;
  sourceUrl: string | null;
  firstSeenAt: string;
  lastSeenAt: string;
}

export interface ScrapedJobsPage {
  jobs: ScrapedJobItem[];
  page: number;
  hasMore: boolean;
}

export interface JobPost {
  id: string;
  facebookGroupId?: string;
  roles?: string[];
  title: string;
  salaryInfo?: string;
  requirements?: string;
  location?: string;
  employerName?: string;
  /** Employer logo (HTTPS). Absent when the source has none. */
  employerLogoUrl?: string | null;
  contactPhone?: string;
  specificAddress?: string;
  locations?: Array<{ province?: string; district?: string; exactAddress?: string }>;
  workingHours?: string;
  workingDays?: string;
  holidayBonuses?: string;
  otherBenefits?: string;
  sourceUrl: string;
  platform: string;
  externalId: string;
  postedDate: string;

  jobInfo?: string;
  gender?: string;
  vacancies?: number;
  workingFormat?: string;
  ageRequirement?: string;
  experience?: string;
  /** Up to three labels from the shared occupation catalog. */
  occupations?: string[];
  /** The employer's industry (Vieclam24h only). */
  industry?: string | null;
  /** Application deadline (ISO, UTC). `expiryIsEstimated` is true when it is posting date + the admin-set default. */
  expiresAt?: string | null;
  expiryIsEstimated?: boolean;
}

// Dedicated DTOs for Vieclam24h
export interface Vieclam24hScrapeDto {
  keyword: string;
  province?: string;
  district?: string;
  jobType?: string;
  maxJobs: number;
}

export interface Vieclam24hSearchDto {
  keyword?: string;
  location?: string;
  jobType?: string;
  page?: number;
  pageSize?: number;
  occupation?: string;
  includeExpired?: boolean;
}

// Dedicated DTOs for Facebook Groups
export interface FacebookScrapeDto {
  facebookGroupId?: string;
  facebookGroupUrl?: string;
  facebookSearchKeyword?: string;
  maxJobs: number;
}

export interface FacebookSearchDto {
  facebookGroupId: string;
  keyword?: string;
  page?: number;
  pageSize?: number;
  occupation?: string;
  includeExpired?: boolean;
}

export interface OccupationCount {
  name: string;
  count: number;
}

// Legacy / Internal shared DTO
export interface SearchCriteriaDto {
  FacebookGroupId?: string;
  Page?: number;
  PageSize?: number;
  // Shared
  Keyword: string;
  Location: string;
  JobType: string;
  Sources: string[];
  MaxJobs: number;
  // Vieclam24h
  Province?: string;
  District?: string;
  // Facebook Groups scraper (apify/facebook-groups-scraper)
  FacebookGroupUrl?: string;
  FacebookSearchKeyword?: string;
  // Stored-job search only
  Occupation?: string;
  IncludeExpired?: boolean;
}

export interface JobSearchResponse {
  requestId: string | null;
  jobs: JobPost[];
  requestedCount: number;
  missingCount: number;
  status: 'pending' | 'scraping' | 'processing' | 'partial' | 'complete' | 'failed';
  facebookGroupId?: string;
  page?: number;
  hasMore?: boolean;
  isScraping: boolean;
  canRetry?: boolean;
  fetchedCount?: number;
  insertedCount?: number;
  updatedCount?: number;
  unchangedCount?: number;
  rejectedCount?: number;
  failedCount?: number;
  message?: string;
}

export interface FacebookGroup {
  id: string;
  name: string;
  canonicalUrl: string;
  jobCount: number;
  lastSuccessfulScrapedAt?: string;
  lastFetchedCount?: number;
}

export interface RunHistoryItem {
  id: string;
  platform: string;
  groupName: string | null;
  createdAt: string;
  completedAt: string | null;
  status: JobSearchResponse['status'];
  message: string | null;
  requestedLimit: number;
  fetchedCount: number;
  insertedCount: number;
  updatedCount: number;
  failedCount: number;
  canRetry: boolean;
}

export interface RunHistoryResponse {
  runs: RunHistoryItem[];
  page: number;
  hasMore: boolean;
}

/** One scrape run in the usage history. `usedGroupSlot` is true when it consumed a daily Facebook group slot. */
export interface UsageRunItem {
  id: string;
  platform: string;
  groupName: string | null;
  keyword: string | null;
  location: string | null;
  createdAt: string;
  status: JobSearchResponse['status'];
  requestedLimit: number;
  fetchedCount: number;
  insertedCount: number;
  updatedCount: number;
  usedGroupSlot: boolean;
}

/** Runs of one Vietnam-time day; `date` is yyyy-MM-dd. */
export interface UsageDay {
  date: string;
  groupSlotsUsed: number;
  newJobs: number;
  updatedJobs: number;
  runs: UsageRunItem[];
}

export interface UsageResponse {
  days: UsageDay[];
}