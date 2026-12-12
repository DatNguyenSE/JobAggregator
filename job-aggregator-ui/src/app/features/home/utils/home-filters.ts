import { JobUserStatusFilter } from '../../jobs/models/job.model';
import { PROFILE_PARAM_LABELS, ProfileFilterParam } from '../../profile/utils/profile-filter';

export type HomeSource = 'all' | 'vieclam24h' | 'facebook';

/** The Home filters kept across reloads. The keyword is not here: it lives in the address (?q=). */
export interface HomeFilters {
  source: HomeSource;
  jobType: string;
  occupation: string | null;
  includeExpired: boolean;
  experienceLevels: string[];
  province: string | null;
  district: string | null;
  groupId: string | null;
  /** The "Lọc theo hồ sơ" parts in effect, or null when that filter is off. */
  profileParams: ProfileFilterParam[] | null;
  /** The "Trạng thái" filter on the user's own marks, or null for every job. */
  userStatus: HomeStatusFilter | null;
}

/** "Trạng thái" choices. `hide-rejected` keeps unmarked and applied jobs. */
export type HomeStatusFilter = 'hide-rejected' | JobUserStatusFilter;

export const HOME_STATUS_OPTIONS: { value: HomeStatusFilter; label: string }[] = [
  { value: 'hide-rejected', label: 'Ẩn tin đã từ chối' },
  { value: 'none', label: 'Chưa đánh dấu' },
  { value: 'applied', label: 'Đã ứng tuyển' },
  { value: 'rejected', label: 'Đã từ chối' },
];

/** The search API values behind a "Trạng thái" choice. */
export function statusFilterValues(choice: HomeStatusFilter | null): JobUserStatusFilter[] {
  if (!choice) return [];
  return choice === 'hide-rejected' ? ['none', 'applied'] : [choice];
}

export const DEFAULT_HOME_FILTERS: HomeFilters = {
  source: 'all',
  jobType: '',
  occupation: null,
  includeExpired: false,
  experienceLevels: [],
  province: null,
  district: null,
  groupId: null,
  profileParams: null,
  userStatus: null,
};

const SOURCES: readonly HomeSource[] = ['all', 'vieclam24h', 'facebook'];

/** One key per account, so two people sharing a browser do not get each other's filters. */
export function homeFiltersKey(userId: string | null | undefined): string {
  return `gomviec.home-filters.${userId || 'anonymous'}`;
}

/** The saved filters, each field checked; anything missing or malformed falls back to the default. */
export function readHomeFilters(raw: string | null): HomeFilters {
  if (!raw) return { ...DEFAULT_HOME_FILTERS };
  let value: unknown;
  try {
    value = JSON.parse(raw);
  } catch {
    return { ...DEFAULT_HOME_FILTERS };
  }
  if (!value || typeof value !== 'object') return { ...DEFAULT_HOME_FILTERS };
  const saved = value as Record<string, unknown>;
  const text = (key: string): string | null =>
    typeof saved[key] === 'string' && (saved[key] as string).trim() ? (saved[key] as string) : null;
  const texts = (key: string): string[] =>
    Array.isArray(saved[key])
      ? (saved[key] as unknown[]).filter((v): v is string => typeof v === 'string')
      : [];
  const params = texts('profileParams').filter(
    (p): p is ProfileFilterParam => p in PROFILE_PARAM_LABELS,
  );
  const province = text('province');
  return {
    source: SOURCES.includes(saved['source'] as HomeSource)
      ? (saved['source'] as HomeSource)
      : 'all',
    jobType: text('jobType') ?? '',
    occupation: text('occupation'),
    includeExpired: saved['includeExpired'] === true,
    experienceLevels: texts('experienceLevels'),
    province,
    // A district only means something inside its province.
    district: province ? text('district') : null,
    groupId: text('groupId'),
    profileParams: Array.isArray(saved['profileParams']) && params.length ? params : null,
    userStatus:
      HOME_STATUS_OPTIONS.find((option) => option.value === saved['userStatus'])?.value ?? null,
  };
}

/** True when nothing differs from the default, so storage can be cleared instead of written. */
export function isDefaultHomeFilters(filters: HomeFilters): boolean {
  return JSON.stringify(filters) === JSON.stringify(DEFAULT_HOME_FILTERS);
}

export function loadHomeFilters(userId: string | null | undefined): HomeFilters {
  try {
    return readHomeFilters(localStorage.getItem(homeFiltersKey(userId)));
  } catch {
    // Storage may be unavailable in a restricted browser session.
    return { ...DEFAULT_HOME_FILTERS };
  }
}

export function saveHomeFilters(userId: string | null | undefined, filters: HomeFilters): void {
  try {
    const key = homeFiltersKey(userId);
    if (isDefaultHomeFilters(filters)) localStorage.removeItem(key);
    else localStorage.setItem(key, JSON.stringify(filters));
  } catch {
    // Keeping filters is a convenience; ignore a full or blocked storage.
  }
}
