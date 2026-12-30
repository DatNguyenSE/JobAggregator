import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { IconComponent } from '../../../../shared/components/icon/icon';

/** Ring geometry: 2 * pi * r for r = 52. */
const RING_LENGTH = 326.73;

/** How many Facebook groups the user can still scrape today, and the limits behind that number. */
@Component({
  selector: 'app-usage-overview',
  imports: [StatePanelComponent, DatePipe, IconComponent, RouterLink],
  templateUrl: './usage-overview.html',
  styleUrl: './usage-overview.scss',
})
export class UsageOverviewPage {
  readonly auth = inject(AuthService);
  readonly user = computed(() => this.auth.user());
  readonly limits = computed(() => this.user()?.limits);
  /** Admins are not held to the daily quota, so the 0/0 counters would only mislead. */
  readonly unlimited = computed(() => this.auth.isAdmin());
  readonly canScrape = computed(() => this.user()?.canScrape === true || this.auth.isAdmin());
  readonly planLabel = computed(() =>
    this.auth.isAdmin() ? 'Admin' : (this.user()?.plan ?? 'Free'),
  );
  readonly remaining = computed(() => {
    const limits = this.limits();
    return limits ? Math.max(0, limits.facebookGroupLimit - limits.groupsUsed) : 0;
  });
  /** Share of today's groups still free, 0 to 1. */
  readonly fraction = computed(() => {
    const limits = this.limits();
    return limits && limits.facebookGroupLimit > 0
      ? this.remaining() / limits.facebookGroupLimit
      : 0;
  });
  readonly ringLength = RING_LENGTH;
  readonly dashOffset = computed(() => RING_LENGTH * (1 - this.fraction()));
  /** The ring turns amber when one group is left and red when none is. */
  readonly tone = computed(() => {
    const limits = this.limits();
    if (!limits || limits.facebookGroupLimit === 0) return 'none';
    if (this.remaining() === 0) return 'empty';
    return this.remaining() === 1 && limits.facebookGroupLimit > 1 ? 'low' : 'ok';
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
