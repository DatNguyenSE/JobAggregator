import { HttpClient } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { API_BASE_URL } from '../../../../core/config/api.config';
import { AppError } from '../../../../core/errors/app-error';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { UserAvatarComponent } from '../../../../shared/components/user-avatar/user-avatar';
import { foldText } from '../../../../shared/utils/text';
import { LOCATIONS } from '../../../jobs/data/locations';
import {
  ProfilePayload,
  completeness,
  describeExperience,
  describeSalary,
  formatVnd,
  joinList,
  splitList,
  toTotalMonths,
  toYearsMonths,
} from '../../utils/profile-form';

type ProfileResponse = {
  profile: { [K in keyof ProfilePayload]: ProfilePayload[K] | null } | null;
};

const SHIFT_PRESETS = ['Ca sáng', 'Ca chiều', 'Ca tối', 'Cuối tuần', 'Linh hoạt'];
const SKILL_SUGGESTIONS = [
  'Giao tiếp tốt',
  'Làm việc nhóm',
  'Thành thạo Excel',
  'Chăm sóc khách hàng',
  'Tiếng Anh giao tiếp',
  'Chăm chỉ, trung thực',
];
/** Server limits. */
const SKILLS_MAX_LENGTH = 500;
const SKILL_MAX_LENGTH = 40;
/** Ring geometry: 2 * pi * r for r = 34. */
const RING_LENGTH = 213.63;

/** The user's job-search profile. It is the input for suggesting jobs that fit the person. */
@Component({
  selector: 'app-profile',
  imports: [FormsModule, IconComponent, LogoLoaderComponent, RouterLink, UserAvatarComponent],
  templateUrl: './profile.html',
  styleUrl: './profile.scss',
})
export class ProfilePage {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly auth = inject(AuthService);
  private readonly url = inject(API_BASE_URL) + 'account/profile';
  private savedTimer?: ReturnType<typeof setTimeout>;
  private lastResponse: ProfileResponse | null = null;

  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly hasProfile = signal(false);
  readonly error = signal('');
  readonly saved = signal(false);
  readonly problems = signal<Record<string, string[]>>({});

  // Form fields. Each is a signal so the summary, the progress ring and "unsaved" follow every keystroke.
  readonly title = signal('');
  readonly skills = signal<string[]>([]);
  readonly skillDraft = signal('');
  readonly years = signal<number | null>(null);
  readonly months = signal<number | null>(null);
  readonly shifts = signal<string[]>([]);
  readonly province = signal('');
  readonly district = signal('');
  readonly salaryMin = signal<number | null>(null);
  readonly salaryMax = signal<number | null>(null);
  readonly salaryPeriod = signal('');

  private readonly snapshot = signal('');

  readonly payload = computed<ProfilePayload>(() => ({
    desiredJobTitle: this.title().trim(),
    skills: joinList(this.skills()),
    experienceMonths: toTotalMonths(this.years(), this.months()),
    province: this.province(),
    district: this.district(),
    preferredShifts: joinList(this.shifts()),
    salaryMinVnd: this.salaryMin(),
    salaryMaxVnd: this.salaryMax(),
    salaryPeriod: this.salaryPeriod(),
  }));

  readonly dirty = computed(() => JSON.stringify(this.payload()) !== this.snapshot());
  readonly justSaved = computed(() => this.saved() && !this.dirty());
  readonly meter = computed(() => completeness(this.payload()));
  readonly dashOffset = computed(() => RING_LENGTH * (1 - this.meter().percent / 100));
  readonly ringLength = RING_LENGTH;
  readonly formatVnd = formatVnd;

  readonly experienceText = computed(() => describeExperience(this.payload().experienceMonths));
  readonly salaryText = computed(() =>
    describeSalary(this.salaryMin(), this.salaryMax(), this.salaryPeriod()),
  );
  readonly areaText = computed(() =>
    [this.district(), this.province()].filter((part) => part !== '').join(', '),
  );

  readonly name = computed(() => this.auth.user()?.displayName?.trim() || 'Hồ sơ của bạn');
  readonly avatarUrl = computed(() => this.auth.user()?.avatarUrl ?? '');
  readonly avatarName = computed(() => this.auth.user()?.displayName || this.auth.email() || '');
  /** Job matching is a Pro feature. Everyone can fill in and save the profile. */
  readonly isPro = this.auth.isPro;

  readonly shiftOptions = computed(() => {
    const extra = this.shifts().filter((shift) => !SHIFT_PRESETS.includes(shift));
    return [...SHIFT_PRESETS, ...extra];
  });
  readonly skillSuggestions = computed(() => {
    const have = new Set(this.skills().map(foldText));
    return SKILL_SUGGESTIONS.filter((skill) => !have.has(foldText(skill)));
  });

  // A saved province or district that is not in the list stays selectable instead of vanishing.
  readonly provinceOptions = computed(() => {
    const names = LOCATIONS.map((location) => location.province);
    const current = this.province();
    return current && !names.includes(current) ? [current, ...names] : names;
  });
  readonly districtOptions = computed(() => {
    const names =
      LOCATIONS.find((location) => location.province === this.province())?.districts ?? [];
    const current = this.district();
    return current && !names.includes(current) ? [current, ...names] : [...names];
  });

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.savedTimer));
    this.load();
  }

  load(): void {
    this.busy.set(true);
    this.error.set('');
    this.http
      .get<ProfileResponse>(this.url)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false)),
      )
      .subscribe({
        next: (response) => this.apply(response),
        error: () => this.error.set('Không thể tải hồ sơ. Hãy thử lại.'),
      });
  }

  save(): void {
    if (this.busy() || !this.dirty()) return;
    this.busy.set(true);
    this.saved.set(false);
    this.error.set('');
    this.problems.set({});
    this.http
      .put<ProfileResponse>(this.url, this.payload())
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false)),
      )
      .subscribe({
        next: (response) => {
          this.apply(response);
          this.saved.set(true);
          clearTimeout(this.savedTimer);
          this.savedTimer = setTimeout(() => this.saved.set(false), 3500);
        },
        error: (error: unknown) => {
          if (
            error instanceof AppError &&
            error.fieldErrors &&
            Object.keys(error.fieldErrors).length
          ) {
            this.problems.set(error.fieldErrors);
            this.error.set('Kiểm tra các trường được đánh dấu.');
          } else {
            this.error.set(
              error instanceof AppError ? error.message : 'Không thể lưu hồ sơ. Hãy thử lại.',
            );
          }
        },
      });
  }

  /** Puts every field back to what is stored. */
  discard(): void {
    if (this.lastResponse) this.apply(this.lastResponse);
    this.problems.set({});
    this.error.set('');
  }

  // ── Skills ──────────────────────────────────────────────────────────────
  onSkillInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    // A typed or pasted comma ends the tag, so "Excel, Word" becomes two tags.
    if (/[,;]/.test(value)) {
      this.addSkills(value);
      this.skillDraft.set('');
      (event.target as HTMLInputElement).value = '';
    } else {
      this.skillDraft.set(value);
    }
  }

  onSkillKey(event: KeyboardEvent): void {
    if (event.key === 'Enter') {
      event.preventDefault();
      this.commitSkill();
    } else if (event.key === 'Backspace' && !this.skillDraft() && this.skills().length) {
      this.skills.update((list) => list.slice(0, -1));
    }
  }

  commitSkill(): void {
    this.addSkills(this.skillDraft());
    this.skillDraft.set('');
  }

  addSkills(text: string): void {
    const added = splitList(text).map((skill) => skill.slice(0, SKILL_MAX_LENGTH));
    if (!added.length) return;
    const next = splitList(joinList([...this.skills(), ...added]));
    if (joinList(next).length <= SKILLS_MAX_LENGTH) this.skills.set(next);
  }

  removeSkill(skill: string): void {
    this.skills.update((list) => list.filter((item) => item !== skill));
  }

  // ── Shifts, area, pay ───────────────────────────────────────────────────
  toggleShift(shift: string): void {
    this.shifts.update((list) =>
      list.includes(shift) ? list.filter((item) => item !== shift) : [...list, shift],
    );
  }

  setProvince(value: string): void {
    this.province.set(value);
    this.district.set('');
  }

  setSalary(bound: 'min' | 'max', value: number | null): void {
    (bound === 'min' ? this.salaryMin : this.salaryMax).set(value);
    // The server wants a period with any amount; month is the common case.
    if (value !== null && !this.salaryPeriod()) this.salaryPeriod.set('month');
  }

  private apply(response: ProfileResponse): void {
    const profile = response.profile;
    const { years, months } = toYearsMonths(profile?.experienceMonths ?? null);
    this.title.set(profile?.desiredJobTitle ?? '');
    this.skills.set(splitList(profile?.skills));
    this.skillDraft.set('');
    this.years.set(years);
    this.months.set(months);
    // Stored shifts may be free text from before; known ones snap to the preset spelling.
    this.shifts.set(
      splitList(profile?.preferredShifts).map(
        (shift) => SHIFT_PRESETS.find((preset) => foldText(preset) === foldText(shift)) ?? shift,
      ),
    );
    this.province.set(profile?.province ?? '');
    this.district.set(profile?.district ?? '');
    this.salaryMin.set(profile?.salaryMinVnd ?? null);
    this.salaryMax.set(profile?.salaryMaxVnd ?? null);
    this.salaryPeriod.set(profile?.salaryPeriod ?? '');
    this.hasProfile.set(!!profile?.desiredJobTitle);
    this.lastResponse = response;
    this.snapshot.set(JSON.stringify(this.payload()));
    this.loaded.set(true);
  }
}
