import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CompanyAvatarComponent } from '../../../../shared/components/company-avatar/company-avatar';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JOB_USER_STATUS_LABELS, JobPost } from '../../models/job.model';
import {
  describeExpiry,
  formatPosted,
  formatSalary,
  parseSalary,
  shorten,
} from '../../utils/job-format';

/** Compact job card for browsing the stored job catalog. */
@Component({
  selector: 'app-job-tile',
  imports: [IconComponent, CompanyAvatarComponent, RouterLink],
  templateUrl: './job-tile.html',
  styleUrl: './job-tile.scss',
})
export class JobTileComponent {
  readonly job = input.required<JobPost>();
  /** The user's own mark, shown as a label; it is changed on the detail page. */
  readonly status = computed(() => this.job().userStatus ?? null);
  readonly statusLabels = JOB_USER_STATUS_LABELS;

  readonly isFacebook = computed(() => this.job().platform?.toLowerCase() === 'facebook');
  readonly sourceLabel = computed(() => (this.isFacebook() ? 'Facebook' : 'Vieclam24h'));

  readonly salary = computed(() => formatSalary(this.job().salaryInfo));
  private readonly pay = computed(() => parseSalary(this.job().salaryInfo));
  /** Up to two other pay items (allowance, bonus, other roles), shortened to fit a chip. */
  readonly extraPay = computed(() =>
    this.pay()
      .extras.slice(0, 2)
      .map((item) => shorten(item, 30)),
  );
  readonly morePay = computed(() => Math.max(0, this.pay().extras.length - 2));
  readonly posted = computed(() => formatPosted(this.job().postedDate));
  private readonly labels = computed(() => (this.job().occupations ?? []).filter(Boolean));
  readonly tags = computed(() => this.labels().slice(0, 2));
  readonly moreTags = computed(() => Math.max(0, this.labels().length - 2));
  readonly expiry = computed(() =>
    describeExpiry(this.job().expiresAt, this.job().expiryIsEstimated),
  );
  readonly experience = computed(() => {
    const value = this.job().experience?.trim();
    return value && !/^không yêu cầu$/i.test(value) ? value : '';
  });
}
