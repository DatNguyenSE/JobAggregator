import { HttpClient } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AccountTabsComponent } from '../../../../shared/components/account-tabs/account-tabs';
import { finalize } from 'rxjs';
import { API_BASE_URL } from '../../../../core/config/api.config';
import { AppError } from '../../../../core/errors/app-error';

const emptyProfile = {
  desiredJobTitle: '',
  skills: '',
  experienceMonths: null as number | null,
  province: '',
  district: '',
  preferredShifts: '',
  salaryMinVnd: null as number | null,
  salaryMaxVnd: null as number | null,
  salaryPeriod: '',
};

type ProfileForm = typeof emptyProfile;
type ProfileResponse = {
  canEdit: boolean;
  profile: { [K in keyof ProfileForm]: ProfileForm[K] | null } | null;
};

@Component({
  selector: 'app-user-profile',
  imports: [FormsModule, AccountTabsComponent],
  templateUrl: './user-profile.html',
  styleUrl: './user-profile.scss',
})
export class UserProfilePage {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly url = inject(API_BASE_URL) + 'account/profile';
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly canEdit = signal(false);
  readonly hasProfile = signal(false);
  readonly error = signal('');
  readonly saved = signal(false);
  readonly problems = signal<Record<string, string[]>>({});
  form = { ...emptyProfile };

  constructor() {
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
    if (this.busy() || !this.canEdit()) return;
    this.busy.set(true);
    this.saved.set(false);
    this.error.set('');
    this.problems.set({});
    this.http
      .put<ProfileResponse>(this.url, this.form)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false)),
      )
      .subscribe({
        next: (response) => {
          this.apply(response);
          this.saved.set(true);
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
              error instanceof AppError && error.status === 403
                ? 'Bạn cần gói Pro còn hiệu lực để chỉnh sửa hồ sơ.'
                : error instanceof AppError
                  ? error.message
                  : 'Không thể lưu hồ sơ. Hãy thử lại.',
            );
          }
        },
      });
  }

  private apply(response: ProfileResponse): void {
    this.form = {
      desiredJobTitle: response.profile?.desiredJobTitle ?? '',
      skills: response.profile?.skills ?? '',
      experienceMonths: response.profile?.experienceMonths ?? null,
      province: response.profile?.province ?? '',
      district: response.profile?.district ?? '',
      preferredShifts: response.profile?.preferredShifts ?? '',
      salaryMinVnd: response.profile?.salaryMinVnd ?? null,
      salaryMaxVnd: response.profile?.salaryMaxVnd ?? null,
      salaryPeriod: response.profile?.salaryPeriod ?? '',
    };
    this.canEdit.set(response.canEdit);
    this.hasProfile.set(!!response.profile?.desiredJobTitle);
    this.loaded.set(true);
  }
}
