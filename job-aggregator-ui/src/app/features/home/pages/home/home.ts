import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { FilterPopoverComponent } from '../../../../shared/components/filter-popover/filter-popover';
import { IconComponent } from '../../../../shared/components/icon/icon';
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
  SENIORITY_LEVEL_LABELS,
  SearchCriteriaDto,
  SeniorityLevel,
} from '../../../jobs/models/job.model';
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
type Source = 'all' | 'vieclam24h' | 'facebook';

const PAGE_SIZE = 24;

/** Home: browse the stored job catalog as cards. Reads PostgreSQL only; never starts a scrape. */
@Component({
  selector: 'app-home',
  imports: [
    FilterPopoverComponent,
    IconComponent,
    JobTileComponent,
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
  readonly experienceLevels = signal<string[]>([]);
  readonly seniorityLevels = signal<string[]>([]);
  readonly experienceOptions = (Object.keys(EXPERIENCE_LEVEL_LABELS) as ExperienceLevel[]).map(
    (value) => ({ value, label: EXPERIENCE_LEVEL_LABELS[value] }),
  );
  readonly seniorityOptions = (Object.keys(SENIORITY_LEVEL_LABELS) as SeniorityLevel[]).map(
    (value) => ({ value, label: SENIORITY_LEVEL_LABELS[value] }),
  );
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
  private applyProfileWhenLoaded = false;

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
    const seniority = describeRange(this.seniorityOptions, this.seniorityLevels());
    if (seniority) {
      rows.push({
        key: 'seniority',
        label: `Cấp bậc: ${seniority}`,
        remove: () => this.setSeniorityLevels([]),
      });
    }
    return rows;
  });
  /** True while an experience or seniority filter is on. */
  readonly levelFilterOn = computed(
    () => this.experienceLevels().length > 0 || this.seniorityLevels().length > 0,
  );
  readonly canScrape = computed(() => this.auth.isAdmin() || this.auth.user()?.canScrape === true);
  readonly sourceLabel = computed(() =>
    this.source() === 'facebook'
      ? 'Nhóm Facebook'
      : this.source() === 'vieclam24h'
        ? 'Vieclam24h'
        : 'Vieclam24h và nhóm Facebook',
  );

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.keyword.set(params.get('q') ?? '');
      // ?profile=1 (the button on the profile page) turns the profile filter on once the profile is here.
      if (params.get('profile') === '1') {
        if (this.profileLoaded()) this.applyProfileFilter(false);
        else this.applyProfileWhenLoaded = true;
      }
      if (!this.applyProfileWhenLoaded) this.reload();
    });
    this.loadProfile();
    this.loadOccupations();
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
    if (source === 'facebook' && !this.groups().length) this.loadGroups();
    else this.reload();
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

  setExperienceLevels(values: string[]): void {
    this.experienceLevels.set(values);
    this.reload();
  }

  setSeniorityLevels(values: string[]): void {
    this.seniorityLevels.set(values);
    this.reload();
  }

  /** null = every group. */
  setGroup(id: string | null): void {
    this.groupId.set(id);
    this.reload();
  }

  /** Turns off every filter in the chip row with a single request. */
  clearFilters(): void {
    const hadKeyword = this.keyword() !== '';
    this.occupation.set(null);
    this.experienceLevels.set([]);
    this.seniorityLevels.set([]);
    this.profileOn.set(false);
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
      this.applyProfileWhenLoaded = true;
      return;
    }
    const all = this.profile() ? availableParams(this.profile()!) : [];
    if (!all.length) {
      void this.router.navigate(['/profile']);
      return;
    }
    this.profileDraft.set(new Set(all));
    this.applyProfileFilter();
  }

  clearProfileFilter(): void {
    this.profileOn.set(false);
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
          this.profile.set(profile);
          this.profileDraft.set(new Set(availableParams(profile)));
          this.profileLoaded.set(true);
          if (this.applyProfileWhenLoaded) {
            this.applyProfileWhenLoaded = false;
            this.applyProfileFilter(true);
          }
        },
        error: () => {
          // The filter is a convenience; the list works without it.
          this.profileLoaded.set(true);
          if (this.applyProfileWhenLoaded) {
            this.applyProfileWhenLoaded = false;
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

  private loadGroups(): void {
    this.request?.unsubscribe();
    this.groupsRequest?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.jobs.set([]);
    this.groupsRequest = this.api.getGroups(1).subscribe({
      next: ({ groups }) => {
        this.groups.set(groups);
        // Default is every group; the user can narrow to one.
        this.groupId.set(null);
        this.reload();
      },
      error: () => {
        this.loading.set(false);
        this.error.set('Không thể tải danh sách nhóm Facebook. Vui lòng thử lại.');
      },
    });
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
      SeniorityLevels: [...this.seniorityLevels()],
      // Profile filter parts (and the province, which replaces the empty Location above).
      ...this.profileCriteria(),
    };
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
