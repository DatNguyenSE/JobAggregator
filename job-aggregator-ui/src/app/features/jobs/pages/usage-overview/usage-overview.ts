import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { AccountTabsComponent } from '../../../../shared/components/account-tabs/account-tabs';

/** How many Facebook groups the user can still scrape today, and the limits behind that number. */
@Component({
  selector: 'app-usage-overview',
  imports: [DatePipe, RouterLink, AccountTabsComponent],
  templateUrl: './usage-overview.html',
  styleUrl: './usage-overview.scss',
})
export class UsageOverviewPage {
  readonly auth = inject(AuthService);

  readonly user = computed(() => this.auth.user());
  readonly limits = computed(() => this.user()?.limits);
  readonly canScrape = computed(() => this.user()?.canScrape === true || this.auth.isAdmin());
  readonly planLabel = computed(() => (this.auth.isAdmin() ? 'Admin' : (this.user()?.plan ?? 'Free')));

  readonly remaining = computed(() => {
    const limits = this.limits();
    return limits ? Math.max(0, limits.facebookGroupLimit - limits.groupsUsed) : 0;
  });

  /** One flag per daily slot: true when that slot is already used. Capped so a huge limit stays readable. */
  readonly slots = computed(() => {
    const limits = this.limits();
    if (!limits) return [];
    const total = Math.min(limits.facebookGroupLimit, 24);
    return Array.from({ length: total }, (_, index) => index < limits.groupsUsed);
  });

  /** Time left until the daily quota resets, e.g. "5 giờ 20 phút". */
  readonly resetIn = computed(() => {
    const resetsAt = this.limits()?.resetsAt;
    if (!resetsAt) return '';
    const minutes = Math.max(0, Math.round((new Date(resetsAt).getTime() - Date.now()) / 60_000));
    const hours = Math.floor(minutes / 60);
    return hours > 0 ? `${hours} giờ ${minutes % 60} phút` : `${minutes} phút`;
  });

  constructor() {
    // Refresh the user so the count reflects runs started in other tabs or devices.
    void this.auth.restore().catch(() => {
      /* The interceptor reports session problems; keep showing the last known values. */
    });
  }
}