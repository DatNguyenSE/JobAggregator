import { DatePipe } from '@angular/common';
import { Component, input, linkedSignal, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CompanyAvatarComponent } from '../../../../shared/components/company-avatar/company-avatar';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { JobPost, JobUserStatus } from '../../models/job.model';
import { describeExpiry, formatSalary } from '../../utils/job-format';
import { primaryOccupation } from '../../utils/job-occupation';
import { ApplicationStatusComponent } from '../application-status/application-status';
import { ApplyInfoComponent } from '../apply-info/apply-info';
import { hasApplyInfo } from '../../utils/apply-contact';

interface JobDetailItem {
  label: string;
  value: string;
}

@Component({
  selector: 'app-job-card',
  standalone: true,
  imports: [
    IconComponent,
    DatePipe,
    RouterLink,
    CompanyAvatarComponent,
    ApplicationStatusComponent,
    ApplyInfoComponent,
  ],
  templateUrl: './job-card.html',
  styleUrl: './job-card.scss',
})
export class JobCardComponent {
  readonly job = input.required<JobPost>();
  readonly expanded = input(false);
  readonly isNew = input(false);
  readonly toggled = output<void>();
  /** The user's own mark. Starts from the job and follows the buttons until a new job comes in. */
  readonly status = linkedSignal<JobUserStatus | null>(() => this.job().userStatus ?? null);

  get salary(): string {
    return formatSalary(this.job().salaryInfo);
  }

  /** A single industry tag: the label closest in meaning to the title and roles. */
  get occupation(): string | null {
    const j = this.job();
    return primaryOccupation(j.occupations, [j.title, ...(j.roles ?? [])]);
  }
  get expiry() {
    return describeExpiry(this.job().expiresAt, this.job().expiryIsEstimated);
  }

  get requirementItems(): JobDetailItem[] {
    const j = this.job();
    const items: JobDetailItem[] = [];
    if (j.workingFormat) items.push({ label: 'Hình thức:', value: j.workingFormat });
    if (j.experience) items.push({ label: 'Kinh nghiệm:', value: j.experience });
    if (j.gender) items.push({ label: 'Giới tính:', value: j.gender });
    if (j.vacancies) items.push({ label: 'Số lượng tuyển:', value: `${j.vacancies} người` });
    if (j.ageRequirement) items.push({ label: 'Độ tuổi:', value: j.ageRequirement });
    return items;
  }

  get timeItems(): JobDetailItem[] {
    const j = this.job();
    const items: JobDetailItem[] = [];
    if (j.workingHours) items.push({ label: 'Thời gian làm việc:', value: j.workingHours });
    if (j.workingDays) items.push({ label: 'Ngày làm việc trong tuần:', value: j.workingDays });
    return items;
  }

  get hasEmployerInfo(): boolean {
    const j = this.job();
    return Boolean(
      // The phone is shown under "Cách ứng tuyển".
      j.employerName || j.industry || j.locations?.length || j.specificAddress,
    );
  }

  get hasApplyInfo(): boolean {
    return hasApplyInfo(this.job());
  }

  get hasRequirements(): boolean {
    return this.requirementItems.length > 0 || this.timeItems.length > 0;
  }

  formatLocation(loc: NonNullable<JobPost['locations']>[number]): string {
    if (loc.exactAddress) return loc.exactAddress;
    if (loc.district) return `${loc.district}, ${loc.province}`;
    return loc.province ?? '';
  }
}
