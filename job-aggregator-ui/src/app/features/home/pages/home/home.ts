import { describeError, ErrorView } from '../../../../core/errors/error-view';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { FilterPopoverComponent } from '../../../../shared/components/filter-popover/filter-popover';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';
import { JobTileSkeletonComponent } from '../../../../shared/components/job-tile-skeleton/job-tile-skeleton';
import { RangeFilterComponent } from '../../../../shared/components/range-filter/range-filter';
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
} from '../../../jobs/models/job.model';
import { JobService } from '../../../jobs/services/job.service';
import { ProfileService, toPayload } from '../../../profile/services/profile.service';
import { ProfileFilterParam } from '../../../profile/utils/profile-filter';
import { HomeFilterStore } from '../../services/home-filter.store';
import { HOME_STATUS_OPTIONS, HomeSource } from '../../utils/home-filters';

const PAGE_SIZE = 24;

/**
 * Home: browse the stored job catalog as cards. Reads PostgreSQL only; never starts a scrape.
 * The filters and the request they lead to are in HomeFilterStore; this page loads the list, the occupation
 * labels and the groups, and reloads the list after a filter changes.
 */
@Component({
  selector: 'app-home',
  imports: [
    StatePanelComponent,
    FilterPopoverComponent,
    IconComponent,
    JobTileComponent,
    JobTileSkeletonComponent,
    RangeFilterComponent,
    RouterLink,
    SelectFilterComponent,
  ],
  providers: [HomeFilterStore],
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
  readonly filters = inject(HomeFilterStore);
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
  readonly statusOptions: SelectOption[] = HOME_STATUS_OPTIONS;
  readonly experienceOptions = (Object.keys(EXPERIENCE_LEVEL_LABELS) as ExperienceLevel[]).map(
    (value) => ({ value, label: EXPERIENCE_LEVEL_LABELS[value] }),
  );
  readonly provinceOptions: SelectOption[] = this.filters.provinces.map((province) => ({
    value: province,
    label: province,
  }));
  readonly districtOptions = computed<SelectOption[]>(() =>
    this.filters.districts().map((name) => ({ value: name, label: name })),
  );
  readonly profileIcons: Record<ProfileFilterParam, IconName> = {
    occupations: 'briefcase',
    skills: 'tag',
    province: 'mapPin',
    district: 'mapPin',
    shifts: 'clock',
    salary: 'banknote',
  };

  /** Most common occupation labels for the current source. */
  readonly occupations = signal<OccupationCount[]>([]);
  readonly occupationOptions = computed<SelectOption[]>(() =>
    this.occupations().map((row) => ({ value: row.name, label: row.name, count: row.count })),
  );
  readonly groups = signal<FacebookGroup[]>([]);
  readonly groupOptions = computed<SelectOption[]>(() =>
    this.groups().map((group) => ({ value: group.id, label: group.name, count: group.jobCount })),
  );
  readonly jobs = signal<JobPost[]>([]);
  readonly page = signal(1);
  readonly hasMore = signal(false);
  readonly loading = signal(false);
  readonly error = signal<ErrorView | null>(null);

  readonly canScrape = computed(() => this.auth.isAdmin() || this.auth.user()?.canScrape === true);
  /** Empty result: say why in the user's own terms, then what to change. */
  readonly emptyTitle = computed(() => {
    const f = this.filters;
    if (f.source() === 'facebook' && !this.groups().length) return 'Chưa có nhóm Facebook nào';
    if (f.keyword()) return `Không có tin nào khớp với “${f.keyword()}”`;
    if (f.occupation()) return `Chưa có tin ngành “${f.occupation()}”`;
    return f.hasActiveFilters() ? 'Không có tin khớp bộ lọc' : 'Kho việc làm đang trống';
  });
  readonly emptyMessage = computed(() => {
    const f = this.filters;
    if (f.source() === 'facebook' && !this.groups().length)
      return 'Tin từ các nhóm Facebook sẽ hiện ở đây sau khi có người thu thập.';
    if (f.hasActiveFilters()) return 'Thử nới lỏng điều kiện tìm kiếm để thấy nhiều tin hơn.';
    return 'Chưa có tin tuyển dụng còn hạn. Hãy quay lại sau ít phút.';
  });
  readonly emptyHints = computed(() => {
    const f = this.filters;
    const hints: string[] = [];
    if (f.keyword())
      hints.push('Dùng từ khoá ngắn hơn, ví dụ “kế toán” thay vì “kế toán tổng hợp”.');
    if (f.levelFilterOn())
      hints.push('Nhiều tin không ghi rõ kinh nghiệm nên bị ẩn khi lọc theo mục này.');
    if (f.profileOn())
      hints.push('Bỏ bớt một mục trong “Lọc theo hồ sơ”, ví dụ kỹ năng hoặc ngành nghề.');
    return hints;
  });
  readonly sourceLabel = computed(() =>
    this.filters.source() === 'facebook'
      ? 'Nhóm Facebook'
      : this.filters.source() === 'vieclam24h'
        ? 'Vieclam24h'
        : 'Vieclam24h và nhóm Facebook',
  );

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.filters.keyword.set(params.get('q') ?? '');
      // ?profile=1 (the button on the profile page) turns every part of the profile filter on.
      if (params.get('profile') === '1') this.filters.requestWholeProfile();
      if (!this.filters.waitingForProfile) this.reload();
    });
    this.loadProfile();
    this.loadOccupations();
    if (this.filters.source() === 'facebook') this.loadGroups();
    this.destroyRef.onDestroy(() => {
      this.request?.unsubscribe();
      this.groupsRequest?.unsubscribe();
      this.occupationsRequest?.unsubscribe();
    });
  }

  setSource(source: HomeSource): void {
    if (this.filters.source() === source) return;
    this.filters.selectSource(source);
    this.loadOccupations();
    // The list does not need the groups (no group = every group); they only fill the "Nhóm" picker.
    if (source === 'facebook' && !this.groups().length) this.loadGroups();
    this.reload();
  }

  setJobType(value: string): void {
    this.filters.jobType.set(value);
    this.reload();
  }

  setOccupation(label: string | null): void {
    this.filters.occupation.set(label);
    this.reload();
  }

  setIncludeExpired(value: boolean): void {
    this.filters.includeExpired.set(value);
    this.loadOccupations();
    this.reload();
  }

  setUserStatus(value: string | null): void {
    this.filters.selectUserStatus(value);
    this.reload();
  }

  setExperienceLevels(values: string[]): void {
    this.filters.experienceLevels.set(values);
    this.reload();
  }

  setProvince(province: string | null): void {
    this.filters.selectProvince(province);
    this.reload();
  }

  setDistrict(district: string | null): void {
    this.filters.district.set(district);
    this.reload();
  }

  /** null = every group. */
  setGroup(id: string | null): void {
    this.filters.groupId.set(id);
    this.reload();
  }

  /** Puts every filter back to the default (the source tab stays) with a single request. */
  clearFilters(): void {
    const hadKeyword = this.filters.keyword() !== '';
    this.filters.clear();
    this.loadOccupations();
    // Dropping the ?q= param reloads the list by itself.
    if (hadKeyword) this.clearKeyword();
    else if (!this.dropProfileParam()) this.reload();
  }

  /** The keyword comes from the top bar search (?q=); clearing it drops the query param. */
  clearKeyword(): void {
    void this.router.navigate(['/'], { queryParams: {} });
  }

  applyProfileFilter(): void {
    this.filters.applyProfileDraft();
    this.reload();
  }

  clearProfileFilter(): void {
    this.filters.clearProfile();
    if (!this.dropProfileParam()) this.reload();
  }

  reload(): void {
    this.fetch(1);
  }

  loadMore(): void {
    if (!this.loading() && this.hasMore()) this.fetch(this.page() + 1);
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
          if (this.filters.profileArrived(toPayload(response.profile))) this.reload();
        },
        error: () => {
          if (this.filters.profileUnavailable()) this.reload();
        },
      });
  }

  private loadOccupations(): void {
    this.occupationsRequest?.unsubscribe();
    this.occupationsRequest = this.api
      .getTopOccupations(this.filters.source(), this.filters.includeExpired())
      .subscribe({
        next: (rows) => {
          this.occupations.set(rows);
          // A label that no longer has any job would leave an empty result with no chip to undo it.
          const picked = this.filters.occupation();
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
        const picked = this.filters.groupId();
        if (picked && !groups.some((group) => group.id === picked)) this.setGroup(null);
      },
      // Without the list the picker stays hidden; the jobs of every group still show.
      error: () => this.groups.set([]),
    });
  }

  private fetch(page: number): void {
    this.request?.unsubscribe();
    const id = ++this.requestId;
    this.loading.set(true);
    this.error.set(null);
    if (page === 1) this.jobs.set([]);
    this.request = this.api.searchJobs(this.filters.criteria(page, PAGE_SIZE)).subscribe({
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
        this.error.set(describeError(error));
      },
    });
  }
}
