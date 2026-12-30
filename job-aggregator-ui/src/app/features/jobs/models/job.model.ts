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
  /** How to apply, as the post states it (Facebook only). */
  contactEmail?: string | null;
  /** Required email subject; `{{ho_ten}}` and `{{vi_tri}}` mark the parts the applicant fills in. */
  applySubject?: string | null;
  applyNote?: string | null;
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
  /** The signed-in user's own mark on this job; null or absent means unmarked. */
  userStatus?: JobUserStatus | null;
}

/** A user's own mark on a job. */
export type JobUserStatus = 'applied' | 'rejected';
/** Search filter values: a mark, or `none` for jobs the user has not marked. */
export type JobUserStatusFilter = JobUserStatus | 'none';

export const JOB_USER_STATUS_LABELS: Record<JobUserStatus, string> = {
  applied: 'Đã ứng tuyển',
  rejected: 'Đã từ chối',
};

// Dedicated DTOs for Vieclam24h
export interface Vieclam24hScrapeDto {
  keyword: string;
  province?: string;
  district?: string;
  jobType?: string;
  maxJobs: number;
  experienceLevels?: string[];
  seniorityLevels?: string[];
}

export interface Vieclam24hSearchDto {
  keyword?: string;
  location?: string;
  jobType?: string;
  page?: number;
  pageSize?: number;
  occupation?: string;
  includeExpired?: boolean;
  experienceLevels?: string[];
  seniorityLevels?: string[];
  // Profile filter ("Lọc theo hồ sơ"): each part is independent and optional.
  occupations?: string[];
  skills?: string[];
  shifts?: string[];
  salaryMinVnd?: number;
  salaryMaxVnd?: number;
  salaryPeriod?: string;
  userStatuses?: JobUserStatusFilter[];
}

// Dedicated DTOs for Facebook Groups
export interface FacebookScrapeDto {
  facebookGroupId?: string;
  facebookGroupUrl?: string;
  facebookSearchKeyword?: string;
  maxJobs: number;
  facebookViewOption?: string;
  facebookFreshnessDays?: number;
  experienceLevels?: string[];
  seniorityLevels?: string[];
}

export interface FacebookSearchDto {
  facebookGroupId: string;
  keyword?: string;
  location?: string;
  page?: number;
  pageSize?: number;
  occupation?: string;
  includeExpired?: boolean;
  experienceLevels?: string[];
  seniorityLevels?: string[];
  // Profile filter ("Lọc theo hồ sơ"): each part is independent and optional.
  occupations?: string[];
  skills?: string[];
  shifts?: string[];
  salaryMinVnd?: number;
  salaryMaxVnd?: number;
  salaryPeriod?: string;
  userStatuses?: JobUserStatusFilter[];
}

export interface OccupationCount {
  name: string;
  count: number;
}

/**
 * The criteria of a stored-job search or a scrape, for every source. The routes that read several sources at once
 * (POST /jobs/search and POST /jobs/scrape) take it as it is; for a single source JobService sends that source's
 * own, smaller request.
 */
export interface SearchCriteriaDto {
  facebookGroupId?: string;
  page?: number;
  pageSize?: number;
  // Shared
  keyword: string;
  location: string;
  jobType: string;
  sources: string[];
  maxJobs: number;
  // Vieclam24h
  province?: string;
  district?: string;
  // Facebook Groups scraper (apify/facebook-groups-scraper)
  facebookGroupUrl?: string;
  facebookSearchKeyword?: string;
  facebookViewOption?: string;
  facebookFreshnessDays?: number;
  experienceLevels?: string[];
  seniorityLevels?: string[];
  // Stored-job search only
  occupation?: string;
  includeExpired?: boolean;
  // Profile filter ("Lọc theo hồ sơ"), stored-job search only
  occupations?: string[];
  skills?: string[];
  shifts?: string[];
  salaryMinVnd?: number;
  salaryMaxVnd?: number;
  salaryPeriod?: string;
  /** Stored-job search only: keep jobs with these marks of the current user. Empty = every job. */
  userStatuses?: JobUserStatusFilter[];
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
  targetCount?: number;
  matchedCount?: number;
  examinedCount?: number;
  readCount?: number;
  /** Jobs this run matched, in the order they were found. */
  runJobs?: JobPost[];
  stopReason?: string | null;
  breakdown?: ScrapeBreakdown;
}

export interface ScrapeBreakdown {
  new?: number;
  updated?: number;
  unchanged?: number;
  notRecruitment?: number;
  outsideKeyword?: number;
  outsideWindow?: number;
  tooOld?: number;
  outsideExperience?: number;
  expired?: number;
  failed?: number;
  notNeeded?: number;
}

export type ExperienceLevel =
  'NoExperience' | 'UnderOneYear' | 'OneToTwoYears' | 'ThreeToFiveYears' | 'OverFiveYears';

export type SeniorityLevel = 'Intern' | 'Fresher' | 'Junior' | 'Middle' | 'Senior' | 'Lead';

export const EXPERIENCE_LEVEL_LABELS: Record<ExperienceLevel, string> = {
  NoExperience: 'Không yêu cầu kinh nghiệm',
  UnderOneYear: 'Dưới 1 năm',
  OneToTwoYears: '1 đến 2 năm',
  ThreeToFiveYears: '3 đến 5 năm',
  OverFiveYears: 'Trên 5 năm',
};

export const SENIORITY_LEVEL_LABELS: Record<SeniorityLevel, string> = {
  Intern: 'Thực tập',
  Fresher: 'Fresher',
  Junior: 'Junior',
  Middle: 'Middle',
  Senior: 'Senior',
  Lead: 'Lead',
};

export interface FacebookGroup {
  id: string;
  name: string;
  canonicalUrl: string;
  province?: string | null;
  jobCount: number;
  lastSuccessfulScrapedAt?: string;
  lastFetchedCount?: number;
}

export interface RunHistoryItem {
  id: string;
  platform: string;
  groupName: string | null;
  keyword?: string | null;
  location?: string | null;
  createdAt: string;
  completedAt: string | null;
  status: JobSearchResponse['status'];
  message: string | null;
  requestedLimit: number;
  fetchedCount: number;
  insertedCount: number;
  updatedCount: number;
  failedCount: number;
  matchedCount?: number;
  stopReason?: string | null;
  canRetry: boolean;
}

export interface RunHistoryResponse {
  runs: RunHistoryItem[];
  page: number;
  hasMore: boolean;
}

/** Scrape statistics of the current account (GET /api/jobs/runs/stats?days=N). */
export interface RunStatsTotals {
  runs: number;
  newJobs: number;
  updatedJobs: number;
  /** Jobs that fit the runs' criteria: new + updated + unchanged. */
  matchedJobs: number;
  /** Over finished runs: the jobs asked for, and matched jobs capped at each run's request. */
  requestedJobs: number;
  filledJobs: number;
  runsReachedTarget: number;
  failedRuns: number;
  runningRuns: number;
}
/** One Vietnam-time day (yyyy-MM-dd); every day of the range is present. */
export interface RunStatsDay {
  date: string;
  runs: number;
  newJobs: number;
  updatedJobs: number;
  matchedJobs: number;
}
export interface RunStatsCount {
  name: string;
  runs: number;
  newJobs: number;
}
export interface RunStatsResponse {
  days: number;
  totals: RunStatsTotals;
  daily: RunStatsDay[];
  bySource: RunStatsCount[];
  topGroups: RunStatsCount[];
  topKeywords: RunStatsCount[];
  stopReasons: RunStatsCount[];
} /** One scrape run in the usage history. `usedGroupSlot` is true when it consumed a daily Facebook group slot. */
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
  matchedCount?: number;
  stopReason?: string | null;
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
