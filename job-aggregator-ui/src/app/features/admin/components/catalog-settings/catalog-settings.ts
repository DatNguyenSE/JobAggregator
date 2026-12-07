import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AdminUsersService, CatalogSettings } from '../../services/admin-users.service';

/** Admin card for the number of days after posting that a job without a stated deadline counts as expired. */
@Component({
  selector: 'app-catalog-settings',
  imports: [DatePipe, FormsModule],
  templateUrl: './catalog-settings.html',
  styleUrl: './catalog-settings.scss',
})
export class CatalogSettingsComponent {
  private readonly api = inject(AdminUsersService);
  private readonly destroyRef = inject(DestroyRef);

  readonly min = 1;
  readonly max = 365;
  settings: CatalogSettings | null = null;
  days = 30;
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
          this.busy = false;
        },
        error: (error: unknown) => this.fail(error, 'Không thể tải cài đặt.'),
      });
  }

  get unchanged(): boolean {
    return this.days === this.settings?.defaultExpiryDays;
  }

  save(): void {
    if (!this.settings || this.busy) return;
    const days = Number(this.days);
    if (!Number.isInteger(days) || days < this.min || days > this.max) {
      this.fail(null, `Số ngày phải là số nguyên từ ${this.min} đến ${this.max}.`);
      return;
    }
    this.busy = true;
    this.message = '';
    this.api
      .updateCatalogSettings(this.settings, days, this.reason.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (saved) => {
          this.settings = saved;
          this.days = saved.defaultExpiryDays;
          this.reason = '';
          this.busy = false;
          this.failed = false;
          this.message = `Đã lưu ${saved.defaultExpiryDays} ngày. ${saved.recalculatedJobs} tin có hạn ước tính đã được tính lại.`;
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
