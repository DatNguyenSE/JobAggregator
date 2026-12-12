import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { FilterPopoverComponent } from '../../../../shared/components/filter-popover/filter-popover';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JobTileSkeletonComponent } from '../../../../shared/components/job-tile-skeleton/job-tile-skeleton';
import {
  RangeFilterComponent,
  describeRange,
} from '../../../../shared/components/range-filter/range-filter';
import {
  SelectFilterComponent,
  SelectOption,
} from '../../../../shared/components/select-filter/select-filter';
import { JobTileComponent } from '../../../jobs/components/job-tile/job-tile';
import {
  EXPERIENCE_LEVEL_LABELS,
  ExperienceLevel,
  FacebookGroup,
  JobPost,
  OccupationCount,
  SearchCriteriaDto,
} from '../../../jobs/models/job.model';
import { LOCATIONS } from '../../../jobs/data/locations';
import { JobService } from '../../../jobs/services/job.service';
import { ProfileService, toPayload } from '../../../profile/services/profile.service';
import {
  PROFILE_PARAM_LABELS,
  ProfileFilterCriteria,
  ProfileFilterParam,
  availableParams,
  buildProfileCriteria,
  describeParam,
  describeProfileFilter,
} from '../../../profile/utils/profile-filter';
import { ProfilePayload } from '../../../profile/utils/profile-form';
import {
  HOME_STATUS_OPTIONS,
  HomeFilters,
  HomeSource,
  HomeStatusFilter,
  loadHomeFilters,
  saveHomeFilters,
  statusFilterValues,
} from '../../utils/home-filters';
type Source = HomeSource;

const PAGE_SIZE = 24;

/** Home: browse the stored job catalog as cards. Reads PostgreSQL only; never starts a scrape. */
@Component({
  selector: 'app-home',
  imports: [
    FilterPopoverComponent,
    IconComponent,
    JobTileComponent,
    JobTileSkeletonComponent,
    RangeFilterComponent,
    RouterLink,
    SelectFilterComponent,
  ],
  templateUrl: './home.html',
  styleUrl: './home.scss',
})
export class HomePage {
  private readonly api = inject(JobService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly profiles = inject(ProfileService);
  private request?: Subscription;
  private groupsRequest?: Subscription;
  private occupationsRequest?: Subscription;
  private requestId = 0;

  readonly jobTypes = [
    { value: '', label: 'Tất cả' },
    { value: 'Full-time', label: 'Toàn thời gian' },
    { value: 'Part-time', label: 'Bán thời gian' },
    { value: 'Sinh viên', label: 'Sinh viên' },
  ];
  readonly skeletons = [1, 2, 3, 4, 5, 6];

  readonly source = signal<Source>('all');
  readonly jobType = signal('');
  readonly keyword = signal('');
  /** Most common occupation labels for the current source, and the one the user picked (null = all). */
  readonly occupations = signal<OccupationCount[]>([]);
  readonly occupation = signal<string | null>(null);
  readonly includeExpired = signal(false);
  /** "Trạng thái": the user's own marks to show (null = every job). */
  readonly userStatus = signal<HomeStatusFilter | null>(null);
  readonly statusOptions: SelectOption[] = HOME_STATUS_OPTIONS;
  readonly experienceLevels = signal<string[]>([]);
  readonly experienceOptions = (Object.keys(EXPERIENCE_LEVEL_LABELS) as ExperienceLevel[]).map(
    (value) => ({ value, label: EXPERIENCE_LEVEL_LABELS[value] }),
  );
  /** Area filter: a province, then optionally one of its districts. */
  readonly province = signal<string | null>(null);
  readonly district = signal<string | null>(null);
  readonly provinceOptions: SelectOption[] = LOCATIONS.filter(
    (location) => location.province !== 'Toàn quốc',
  ).map((location) => ({ value: location.province, label: location.province }));
  readonly districtOptions = computed<SelectOption[]>(() => {
    const districts = LOCATIONS.find((l) => l.province === this.province())?.districts ?? [];
    return [...new Set(districts)].map((name) => ({ value: name, label: name }));
  });
  /** "District, Province" or "Province", the format the search API reads. Empty when off. */
  readonly areaFilter = computed(() => {
    const province = this.province();
    if (!province) return '';
    const district = this.district();
    return district ? `${district}, ${province}` : province;
  });
  readonly groups = signal<FacebookGroup[]>([]);
  readonly groupId = signal<string | null>(null);
  readonly jobs = signal<JobPost[]>([]);
  readonly page = signal(1);
  readonly hasMore = signal(false);
  readonly loading = signal(false);
  readonly error = signal('');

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
    this.profileOn() ? `${this.profileParams().size} mục` : null,
  );
  readonly profileCriteria = computed<ProfileFilterCriteria>(() => {
    const profile = this.profile();
    return profile && this.profileOn() ? buildProfileCriteria(profile, this.profileParams()) : {};
  });

  readonly occupationOptions = computed<SelectOption[]>(() =>
    this.occupations().map((row) => ({ value: row.name, label: row.name, count: row.count })),
  );
  readonly groupOptions = computed<SelectOption[]>(() =>
    this.groups().map((group) => ({ value: group.id, label: group.name, count: group.jobCount })),
  );
  /** One removable chip per filter the user has turned on (job type and group are not listed). */
  readonly activeFilters = computed(() => {
    const rows: { key: string; label: string; remove: () => void }[] = [];
    if (this.keyword()) {
      rows.push({
        key: 'keyword',
        label: `Từ khóa: ${this.keyword()}`,
        remove: () => this.clearKeyword(),
      });
    }
    if (this.occupation()) {
      rows.push({
        key: 'occupation',
        label: `Ngành: ${this.occupation()}`,
        remove: () => this.setOccupation(null),
      });
    }
    const profile = this.profile();
    if (profile && this.profileOn()) {
      rows.push({
        key: 'profile',
        label: `Theo hồ sơ: ${describeProfileFilter(profile, this.profileParams())}`,
        remove: () => this.clearProfileFilter(),
      });
    }
    const experience = describeRange(this.experienceOptions, this.experienceLevels());
    if (experience) {
      rows.push({
        key: 'experience',
        label: `Kinh nghiệm: ${experience}`,
        remove: () => this.setExperienceLevels([]),
      });
    }
    if (this.areaFilter()) {
      rows.push({
        key: 'area',
        label: `Khu vực: ${this.areaFilter()}`,
        remove: () => this.setProvince(null),
      });
    }
    const status = HOME_STATUS_OPTIONS.find((option) => option.value === this.userStatus());
    if (status) {
      rows.push({
        key: 'status',
        label: `Trạng thái: ${status.label}`,
        remove: () => this.setUserStatus(null),
      });
    }
    return rows;
  });
  /** True while the experience filter is on. */
  readonly levelFilterOn = computed(() => this.experienceLevels().length > 0);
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
  readonly canScrape = computed(() => this.auth.isAdmin() || this.auth.user()?.canScrape === true);
  readonly sourceLabel = computed(() =>
    this.source() === 'facebook'
      ? 'Nhóm Facebook'
      : this.source() === 'vieclam24h'
        ? 'Vieclam24h'
        : 'Vieclam24h và nhóm Facebook',
  );

  constructor() {
    // Filters from the last visit, until the user clears them.
    const userId = this.auth.user()?.id;
    this.restoreFilters(loadHomeFilters(userId));
    effect(() => saveHomeFilters(userId, this.savedFilters()));
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.keyword.set(params.get('q') ?? '');
      // ?profile=1 (the button on the profile page) turns every part of the profile filter on.
      if (params.get('profile') === '1') {
        if (this.profileLoaded()) this.turnOnWholeProfile(false);
        else this.applyProfileWhenLoaded = 'all';
      }
      if (!this.applyProfileWhenLoaded) this.reload();
    });
    this.loadProfile();
    this.loadOccupations();
    if (this.source() === 'facebook') this.loadGroups();
    this.destroyRef.onDestroy(() => {
      this.request?.unsubscribe();
      this.groupsRequest?.unsubscribe();
      this.occupationsRequest?.unsubscribe();
    });
  }

  setSource(source: Source): void {
    if (this.source() === source) return;
    this.source.set(source);
    this.occupation.set(null);
    this.loadOccupations();
    // The list does not need the groups (no group = every group); they only fill the "Nhóm" picker.
    if (source === 'facebook' && !this.groups().length) this.loadGroups();
    this.reload();
  }

  setJobType(value: string): void {
    this.jobType.set(value);
    this.reload();
  }

  setOccupation(label: string | null): void {
    this.occupation.set(label);
    this.reload();
  }

  setIncludeExpired(value: boolean): void {
    this.includeExpired.set(value);
    this.loadOccupations();
    this.reload();
  }

  setUserStatus(value: string | null): void {
    this.userStatus.set(
      HOME_STATUS_OPTIONS.find((option) => option.value === value)?.value ?? null,
    );
    this.reload();
  }

  setExperienceLevels(values: string[]): void {
    this.experienceLevels.set(values);
    this.reload();
  }

  /** null = every area. A new province drops the district picked for the old one. */
  setProvince(province: string | null): void {
    this.province.set(province);
    this.district.set(null);
    this.reload();
  }

  setDistrict(district: string | null): void {
    this.district.set(district);
    this.reload();
  }

  /** null = every group. */
  setGroup(id: string | null): void {
    this.groupId.set(id);
    this.reload();
  }

  /** Puts every filter back to the default (the source tab stays) with a single request. */
  clearFilters(): void {
    const hadKeyword = this.keyword() !== '';
    this.occupation.set(null);
    this.experienceLevels.set([]);
    this.province.set(null);
    this.district.set(null);
    this.jobType.set('');
    this.includeExpired.set(false);
    this.userStatus.set(null);
    this.groupId.set(null);
    this.profileOn.set(false);
    this.pendingProfileParams.set(null);
    this.loadOccupations();
    // Dropping the ?q= param reloads the list by itself.
    if (hadKeyword) this.clearKeyword();
    else if (!this.dropProfileParam()) this.reload();
  }

  /** The keyword comes from the top bar search (?q=); clearing it drops the query param. */
  clearKeyword(): void {
    void this.router.navigate(['/'], { queryParams: {} });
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
  applyProfileFilter(reload = true): void {
    const draft = this.profileDraft();
    this.profileParams.set(new Set(draft));
    this.profileOn.set(draft.size > 0);
    if (reload) this.reload();
  }

  /** The header button: turns the filter on with every part of the profile. */
  filterByMyProfile(): void {
    if (!this.profileLoaded()) {
      this.applyProfileWhenLoaded = 'all';
      return;
    }
    if (!this.profile() || !availableParams(this.profile()!).length) {
      void this.router.navigate(['/profile']);
      return;
    }
    this.turnOnWholeProfile(true);
  }

  private turnOnWholeProfile(reload: boolean): void {
    const all = this.profile() ? availableParams(this.profile()!) : [];
    this.profileDraft.set(new Set(all));
    this.applyProfileFilter(reload);
  }

  clearProfileFilter(): void {
    this.profileOn.set(false);
    this.pendingProfileParams.set(null);
    if (!this.dropProfileParam()) this.reload();
  }

  /** Removes ?profile= from the address so a refresh does not turn the filter back on. True when it navigated. */
  private dropProfileParam(): boolean {
    if (!this.route.snapshot.queryParamMap.has('profile')) return false;
    void this.router.navigate([], {
      queryParams: { profile: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
    return true;
  }

  private loadProfile(): void {
    this.profiles
      .load()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          const profile = toPayload(response.profile);
          const available = availableParams(profile);
          this.profile.set(profile);
          this.profileDraft.set(new Set(available));
          this.profileLoaded.set(true);
          const wanted = this.applyProfileWhenLoaded;
          if (!wanted) return;
          this.applyProfileWhenLoaded = null;
          this.pendingProfileParams.set(null);
          // Saved parts the profile no longer has (e.g. its skills were emptied) are dropped.
          if (wanted !== 'all')
            this.profileDraft.set(new Set(wanted.filter((p) => available.includes(p))));
          this.applyProfileFilter(true);
        },
        error: () => {
          // The filter is a convenience; the list works without it.
          this.profileLoaded.set(true);
          if (this.applyProfileWhenLoaded) {
            this.applyProfileWhenLoaded = null;
            this.reload();
          }
        },
      });
  }

  reload(): void {
    this.fetch(1);
  }

  loadMore(): void {
    if (!this.loading() && this.hasMore()) this.fetch(this.page() + 1);
  }

  private loadOccupations(): void {
    this.occupationsRequest?.unsubscribe();
    this.occupationsRequest = this.api
      .getTopOccupations(this.source(), this.includeExpired())
      .subscribe({
        next: (rows) => {
          this.occupations.set(rows);
          // A label that no longer has any job would leave an empty result with no chip to undo it.
          const picked = this.occupation();
          if (picked && !rows.some((row) => row.name === picked)) this.setOccupation(null);
        },
        // The chips are a convenience; the job list still works without them.
        error: () => this.occupations.set([]),
      });
  }

  /** Fills the "Nhóm" picker. A saved group that is no longer listed goes back to every group. */
  private loadGroups(): void {
    this.groupsRequest?.unsubscribe();
    this.groupsRequest = this.api.getGroups(1).subscribe({
      next: ({ groups }) => {
        this.groups.set(groups);
        const picked = this.groupId();
        if (picked && !groups.some((group) => group.id === picked)) this.setGroup(null);
      },
      // Without the list the picker stays hidden; the jobs of every group still show.
      error: () => this.groups.set([]),
    });
  }

  /** Puts back filters saved on an earlier visit. */
  private restoreFilters(saved: HomeFilters): void {
    this.source.set(saved.source);
    this.jobType.set(saved.jobType);
    this.occupation.set(saved.occupation);
    this.includeExpired.set(saved.includeExpired);
    this.experienceLevels.set(saved.experienceLevels);
    const province = this.provinceOptions.some((o) => o.value === saved.province)
      ? saved.province
      : null;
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

  private fetch(page: number): void {
    this.request?.unsubscribe();
    const id = ++this.requestId;
    const source = this.source();
    const facebook = source === 'facebook';
    const criteria: SearchCriteriaDto = {
      Keyword: this.keyword(),
      Location: '',
      JobType: source === 'vieclam24h' ? this.jobType() : '',
      Sources: source === 'all' ? ['vieclam24h', 'facebook'] : [source],
      MaxJobs: 0,
      FacebookGroupId: facebook ? (this.groupId() ?? undefined) : undefined,
      Page: page,
      PageSize: PAGE_SIZE,
      Occupation: this.occupation() ?? undefined,
      IncludeExpired: this.includeExpired(),
      ExperienceLevels: [...this.experienceLevels()],
      UserStatuses: statusFilterValues(this.userStatus()),
      // Profile filter parts (and the profile's province, which replaces the empty Location above).
      ...this.profileCriteria(),
    };
    // An area picked in the "Khu vực" filter is more specific than the profile's, so it wins.
    if (this.areaFilter()) criteria.Location = this.areaFilter();
    this.loading.set(true);
    this.error.set('');
    if (page === 1) this.jobs.set([]);
    this.request = this.api.searchJobs(criteria).subscribe({
      next: (response) => {
        if (id !== this.requestId) return;
        const known = page === 1 ? new Set<string>() : new Set(this.jobs().map((j) => j.id));
        const fresh = (response.jobs ?? []).filter((job) => !known.has(job.id));
        this.jobs.update((current) => (page === 1 ? fresh : [...current, ...fresh]));
        this.page.set(response.page ?? page);
        this.hasMore.set(response.hasMore ?? false);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        if (id !== this.requestId) return;
        this.loading.set(false);
        this.error.set(
          error instanceof Error ? error.message : 'Không thể tải việc làm. Vui lòng thử lại.',
        );
      },
    });
  }
}
