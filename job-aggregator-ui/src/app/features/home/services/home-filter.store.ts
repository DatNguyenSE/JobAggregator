import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { AuthService } from '../../../core/auth/services/auth.service';
import { LOCATIONS } from '../../jobs/data/locations';
import { SearchCriteriaDto } from '../../jobs/models/job.model';
import {
  PROFILE_PARAM_LABELS,
  ProfileFilterCriteria,
  ProfileFilterParam,
  availableParams,
  buildProfileCriteria,
  describeParam,
} from '../../profile/utils/profile-filter';
import { ProfilePayload } from '../../profile/utils/profile-form';
import {
  HOME_STATUS_OPTIONS,
  HomeFilters,
  HomeSource,
  HomeStatusFilter,
  describeExperience,
  loadHomeFilters,
  saveHomeFilters,
  statusFilterValues,
} from '../utils/home-filters';

/**
 * The filters of the Home page: what the user picked, the search request that follows from it, and what is kept
 * for the next visit (home-filters.ts). The Home page provides one instance for itself. The store holds no jobs
 * and sends no request: the page changes a filter here and then reloads its list.
 */
@Injectable()
export class HomeFilterStore {
  private readonly userId = inject(AuthService).user()?.id;

  readonly source = signal<HomeSource>('all');
  readonly jobType = signal('');
  /** From the top bar search. It lives in the address (?q=), so it is not saved with the other filters. */
  readonly keyword = signal('');
  /** The occupation label the user picked (null = all). */
  readonly occupation = signal<string | null>(null);
  readonly includeExpired = signal(false);
  /** "Trạng thái": the user's own marks to show (null = every job). */
  readonly userStatus = signal<HomeStatusFilter | null>(null);
  readonly experienceLevels = signal<string[]>([]);
  /** Area filter: a province, then optionally one of its districts. */
  readonly province = signal<string | null>(null);
  readonly district = signal<string | null>(null);
  /** The Facebook group to read (null = every group). Only used on the Facebook tab. */
  readonly groupId = signal<string | null>(null);

  // "Lọc theo hồ sơ": the profile loads once; each part can be switched on or off before applying.
  readonly profile = signal<ProfilePayload | null>(null);
  readonly profileLoaded = signal(false);
  /** The parts ticked in the popover, applied or not. All available parts are ticked by default. */
  readonly profileDraft = signal<ReadonlySet<ProfileFilterParam>>(new Set());
  /** The parts that are in effect. */
  readonly profileParams = signal<ReadonlySet<ProfileFilterParam>>(new Set());
  readonly profileOn = signal(false);
  /**
   * What to turn on once the profile has loaded: every part (?profile=1 or the header button), the parts saved
   * from last time, or nothing. While set, the first list request waits for the profile.
   */
  private applyProfileWhenLoaded: 'all' | ProfileFilterParam[] | null = null;
  /** The saved profile parts while the profile is still loading, so saving does not forget them meanwhile. */
  private readonly pendingProfileParams = signal<ProfileFilterParam[] | null>(null);

  /** Every province that can be picked. */
  readonly provinces: readonly string[] = LOCATIONS.filter(
    (location) => location.province !== 'Toàn quốc',
  ).map((location) => location.province);
  /** The districts of the picked province. */
  readonly districts = computed(() => [
    ...new Set(LOCATIONS.find((l) => l.province === this.province())?.districts ?? []),
  ]);
  /** "District, Province" or "Province", the format the search API reads. Empty when off. */
  readonly areaFilter = computed(() => {
    const province = this.province();
    if (!province) return '';
    const district = this.district();
    return district ? `${district}, ${province}` : province;
  });
  readonly experienceSummary = computed(() => describeExperience(this.experienceLevels()));
  /** True while the experience filter is on. */
  readonly levelFilterOn = computed(() => this.experienceLevels().length > 0);

  /** The parts of the profile that can be used as a filter, each with the profile's value in words. */
  readonly profileRows = computed(() => {
    const profile = this.profile();
    return profile
      ? availableParams(profile).map((param) => ({
          param,
          label: PROFILE_PARAM_LABELS[param],
          value: describeParam(profile, param) ?? '',
        }))
      : [];
  });
  /** What the popover pill shows while the filter is on. */
  readonly profileSummary = computed(() =>
    this.profileOn() ? `Theo hồ sơ · ${this.profileParams().size} mục` : null,
  );
  private readonly profileCriteria = computed<ProfileFilterCriteria>(() => {
    const profile = this.profile();
    return profile && this.profileOn() ? buildProfileCriteria(profile, this.profileParams()) : {};
  });

  /**
   * True when any filter the toolbar shows is on, so "Xóa bộ lọc" has something to clear. Each pill
   * shows its own choice and its own ×, so the choices are not listed again elsewhere.
   */
  readonly hasActiveFilters = computed(
    () =>
      !!this.keyword() ||
      !!this.occupation() ||
      this.profileOn() ||
      this.experienceLevels().length > 0 ||
      !!this.province() ||
      !!this.userStatus() ||
      this.includeExpired() ||
      (this.source() === 'vieclam24h' && !!this.jobType()) ||
      (this.source() === 'facebook' && !!this.groupId()),
  );
  /** Everything kept across reloads (see home-filters.ts). */
  private readonly savedFilters = computed<HomeFilters>(() => ({
    source: this.source(),
    jobType: this.jobType(),
    occupation: this.occupation(),
    includeExpired: this.includeExpired(),
    experienceLevels: [...this.experienceLevels()],
    province: this.province(),
    district: this.district(),
    groupId: this.groupId(),
    profileParams: this.profileOn() ? [...this.profileParams()] : this.pendingProfileParams(),
    userStatus: this.userStatus(),
  }));

  constructor() {
    // Filters from the last visit, until the user clears them.
    this.restore(loadHomeFilters(this.userId));
    effect(() => saveHomeFilters(this.userId, this.savedFilters()));
  }

  /** True while the first list request has to wait for the profile, because a profile filter is about to turn on. */
  get waitingForProfile(): boolean {
    return this.applyProfileWhenLoaded !== null;
  }

  /** The request for one page of the list. */
  criteria(page: number, pageSize: number): SearchCriteriaDto {
    const source = this.source();
    const criteria: SearchCriteriaDto = {
      keyword: this.keyword(),
      location: '',
      jobType: source === 'vieclam24h' ? this.jobType() : '',
      sources: source === 'all' ? ['vieclam24h', 'facebook'] : [source],
      maxJobs: 0,
      facebookGroupId: source === 'facebook' ? (this.groupId() ?? undefined) : undefined,
      page,
      pageSize,
      occupation: this.occupation() ?? undefined,
      includeExpired: this.includeExpired(),
      experienceLevels: [...this.experienceLevels()],
      userStatuses: statusFilterValues(this.userStatus()),
      // Profile filter parts (and the profile's province, which replaces the empty location above).
      ...this.profileCriteria(),
    };
    // An area picked in the "Khu vực" filter is more specific than the profile's, so it wins.
    if (this.areaFilter()) criteria.location = this.areaFilter();
    return criteria;
  }

  /** Another source tab. Its occupation labels differ, so the picked one is dropped. */
  selectSource(source: HomeSource): void {
    this.source.set(source);
    this.occupation.set(null);
  }

  /** null = every area. A new province drops the district picked for the old one. */
  selectProvince(province: string | null): void {
    this.province.set(province);
    this.district.set(null);
  }

  /** A value that is not one of the "Trạng thái" choices counts as every job. */
  selectUserStatus(value: string | null): void {
    this.userStatus.set(
      HOME_STATUS_OPTIONS.find((option) => option.value === value)?.value ?? null,
    );
  }

  /** Puts every filter back to the default. The source tab and the keyword (in the address) stay. */
  clear(): void {
    this.occupation.set(null);
    this.experienceLevels.set([]);
    this.province.set(null);
    this.district.set(null);
    this.jobType.set('');
    this.includeExpired.set(false);
    this.userStatus.set(null);
    this.groupId.set(null);
    this.clearProfile();
  }

  // ── Lọc theo hồ sơ ───────────────────────────────────────────────────────
  isProfileParamDisabled(param: ProfileFilterParam): boolean {
    // A district only means something inside a province.
    return param === 'district' && !this.profileDraft().has('province');
  }

  toggleProfileParam(param: ProfileFilterParam): void {
    this.profileDraft.update((current) => {
      const next = new Set(current);
      if (!next.delete(param)) next.add(param);
      return next;
    });
  }

  /** Uses the ticked parts. Nothing ticked turns the filter off. */
  applyProfileDraft(): void {
    const draft = this.profileDraft();
    this.profileParams.set(new Set(draft));
    this.profileOn.set(draft.size > 0);
  }

  /** ?profile=1: every part of the profile, now when it has loaded and otherwise as soon as it does. */
  requestWholeProfile(): void {
    if (!this.profileLoaded()) {
      this.applyProfileWhenLoaded = 'all';
      return;
    }
    this.profileDraft.set(new Set(availableParams(this.profile())));
    this.applyProfileDraft();
  }

  clearProfile(): void {
    this.profileOn.set(false);
    this.pendingProfileParams.set(null);
  }

  /**
   * The profile has loaded. Returns true when a profile filter was waiting for it and is now on, so the list
   * has to be loaded.
   */
  profileArrived(profile: ProfilePayload): boolean {
    const available = availableParams(profile);
    this.profile.set(profile);
    this.profileDraft.set(new Set(available));
    this.profileLoaded.set(true);
    const wanted = this.applyProfileWhenLoaded;
    if (!wanted) return false;
    this.applyProfileWhenLoaded = null;
    this.pendingProfileParams.set(null);
    // Saved parts the profile no longer has (e.g. its skills were emptied) are dropped.
    if (wanted !== 'all')
      this.profileDraft.set(new Set(wanted.filter((p) => available.includes(p))));
    this.applyProfileDraft();
    return true;
  }

  /**
   * The profile could not be loaded. The filter is a convenience, so the list works without it. Returns true
   * when the first list request was waiting for the profile and has to be sent now.
   */
  profileUnavailable(): boolean {
    this.profileLoaded.set(true);
    if (!this.applyProfileWhenLoaded) return false;
    this.applyProfileWhenLoaded = null;
    return true;
  }

  /** Puts back filters saved on an earlier visit. A province or district that no longer exists is dropped. */
  private restore(saved: HomeFilters): void {
    this.source.set(saved.source);
    this.jobType.set(saved.jobType);
    this.occupation.set(saved.occupation);
    this.includeExpired.set(saved.includeExpired);
    this.experienceLevels.set(saved.experienceLevels);
    const province =
      saved.province !== null && this.provinces.includes(saved.province) ? saved.province : null;
    this.province.set(province);
    this.district.set(
      province &&
        LOCATIONS.find((l) => l.province === province)?.districts.includes(saved.district ?? '')
        ? saved.district
        : null,
    );
    this.groupId.set(saved.groupId);
    this.userStatus.set(saved.userStatus);
    if (saved.profileParams) {
      this.pendingProfileParams.set(saved.profileParams);
      this.applyProfileWhenLoaded = saved.profileParams;
    }
  }
}
