import { IconComponent } from '../../../../shared/components/icon/icon';
import { ErrorViewPipe } from '../../../../shared/pipes/error-view.pipe';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { AlertComponent } from '../../../../shared/components/alert/alert';
import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AdminUsersService, CatalogSettings } from '../../services/admin-users.service';

/** Admin card for the number of days after posting that a job without a stated deadline counts as expired. */
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';

@Component({
  selector: 'app-catalog-settings',
  imports: [
    IconComponent,
    ErrorViewPipe,
    StatePanelComponent,
    AlertComponent,
    DatePipe,
    FormsModule,
    LogoLoaderComponent,
  ],
  templateUrl: './catalog-settings.html',
  styleUrl: './catalog-settings.scss',
})
export class CatalogSettingsComponent {
  private readonly api = inject(AdminUsersService);
  private readonly destroyRef = inject(DestroyRef);

  readonly min = 1;
  readonly max = 365;
  settings: CatalogSettings | null = null;
  readonly maxAgeMin = 1;
  readonly maxAgeMax = 365;
  days = 30;
  maxAgeDays = 90;
  reason = '';
  busy = false;
  message = '';
  failed = false;

  constructor() {
    this.load();
  }

  load(): void {
    this.busy = true;
    this.api
      .catalogSettings()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (settings) => {
          this.settings = settings;
          this.days = settings.defaultExpiryDays;
          this.maxAgeDays = settings.maxPostAgeDays;
          this.busy = false;
        },
        error: (error: unknown) => this.fail(error, 'Không thể tải cài đặt.'),
      });
  }

  get unchanged(): boolean {
    return (
      this.days === this.settings?.defaultExpiryDays &&
      this.maxAgeDays === this.settings?.maxPostAgeDays
    );
  }

  save(): void {
    if (!this.settings || this.busy) return;
    const days = Number(this.days);
    if (!Number.isInteger(days) || days < this.min || days > this.max) {
      this.fail(null, `Số ngày hết hạn cần là số nguyên từ ${this.min} đến ${this.max}.`);
      return;
    }
    const maxAge = Number(this.maxAgeDays);
    if (!Number.isInteger(maxAge) || maxAge < this.maxAgeMin || maxAge > this.maxAgeMax) {
      this.fail(
        null,
        `Số ngày bỏ qua bài Facebook cần là số nguyên từ ${this.maxAgeMin} đến ${this.maxAgeMax}.`,
      );
      return;
    }
    this.busy = true;
    this.message = '';
    this.api
      .updateCatalogSettings(this.settings, days, maxAge, this.reason.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (saved) => {
          this.settings = saved;
          this.days = saved.defaultExpiryDays;
          this.maxAgeDays = saved.maxPostAgeDays;
          this.reason = '';
          this.busy = false;
          this.failed = false;
          this.message = `Tin không ghi hạn sẽ hết hạn sau ${saved.defaultExpiryDays} ngày, bỏ qua bài Facebook cũ hơn ${saved.maxPostAgeDays} ngày. Đã tính lại hạn cho ${saved.recalculatedJobs} tin.`;
        },
        error: (error: unknown) => this.fail(error, 'Không thể lưu cài đặt.'),
      });
  }

  private fail(error: unknown, fallback: string): void {
    this.busy = false;
    this.failed = true;
    this.message = error instanceof Error && error.message ? error.message : fallback;
  }
}
