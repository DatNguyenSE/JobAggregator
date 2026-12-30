import { describeError, ErrorView } from '../../../../core/errors/error-view';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { DatePipe, Location } from '@angular/common';
import { Component, DestroyRef, computed, inject, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { CompanyAvatarComponent } from '../../../../shared/components/company-avatar/company-avatar';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';
import { ApplicationStatusComponent } from '../../components/application-status/application-status';
import { ApplyInfoComponent } from '../../components/apply-info/apply-info';
import { ApplyComposeComponent } from '../../../apply/components/apply-compose/apply-compose';
import { hasApplyInfo } from '../../utils/apply-contact';
import { JobPost, JobUserStatus } from '../../models/job.model';
import { JobService } from '../../services/job.service';
import { describeExpiry, formatPosted, formatSalary, parseSalary } from '../../utils/job-format';
import { toListItems } from '../../utils/job-text';

interface Fact {
  icon: IconName;
  label: string;
  value: string;
}

/** Full detail of one stored job, with long text split into easy-to-scan lists. */
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';

@Component({
  selector: 'app-job-detail',
  imports: [
    StatePanelComponent,
    DatePipe,
    RouterLink,
    IconComponent,
    CompanyAvatarComponent,
    LogoLoaderComponent,
    ApplicationStatusComponent,
    ApplyInfoComponent,
    ApplyComposeComponent,
  ],
  templateUrl: './job-detail.html',
  styleUrl: './job-detail.scss',
})
export class JobDetailPage {
  private readonly api = inject(JobService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly location = inject(Location);
  private request?: Subscription;
  private id = '';

  readonly job = signal<JobPost | null>(null);
  readonly loading = signal(true);
  readonly error = signal<'' | 'notFound' | 'failed'>('');
  readonly failure = signal<ErrorView | null>(null);
  /** The user's own mark, from the loaded job and then the buttons. */
  readonly status = linkedSignal<JobUserStatus | null>(() => this.job()?.userStatus ?? null);
  readonly hasApplyInfo = computed(() => hasApplyInfo(this.job()));
  /** The apply-by-email dialog opened from the header button. */
  readonly composing = signal(false);

  readonly isFacebook = computed(() => this.job()?.platform?.toLowerCase() === 'facebook');
  readonly sourceLabel = computed(() => (this.isFacebook() ? 'Facebook' : 'Vieclam24h'));
  readonly salary = computed(() => formatSalary(this.job()?.salaryInfo));
  /** Every pay line as written, shown as a list when the text says more than the headline amount. */
  readonly payLines = computed(() => {
    const raw = this.job()?.salaryInfo ?? '';
    if (/^\d+\s*-\s*\d+\s*VN[ĐD]$/i.test(raw.trim())) return [];
    const { lines, headline } = parseSalary(raw);
    return lines.length > 1 || (lines[0] && lines[0] !== headline) ? lines : [];
  });
  readonly posted = computed(() => formatPosted(this.job()?.postedDate));
  readonly expiry = computed(() =>
    describeExpiry(this.job()?.expiresAt, this.job()?.expiryIsEstimated),
  );
  readonly description = computed(() => toListItems(this.job()?.jobInfo));
  readonly requirements = computed(() => toListItems(this.job()?.requirements));
  readonly benefits = computed(() => {
    const job = this.job();
    return [...toListItems(job?.holidayBonuses), ...toListItems(job?.otherBenefits)];
  });
  readonly addresses = computed(() =>
    (this.job()?.locations ?? [])
      .map((l) => [l.exactAddress, l.district, l.province].filter(Boolean).join(', '))
      .filter(Boolean),
  );
  readonly labels = computed(() => [
    ...(this.job()?.occupations ?? []),
    ...(this.job()?.roles ?? []),
  ]);

  /** Quick facts shown in the side panel; empty values are left out. */
  readonly facts = computed<Fact[]>(() => {
    const job = this.job();
    if (!job) return [];
    const experience = /^không yêu cầu$/i.test(job.experience?.trim() ?? '') ? '' : job.experience;
    const rows: Array<[IconName, string, string | number | null | undefined]> = [
      ['mapPin', 'Khu vực', job.location],
      ['clock', 'Hình thức', job.workingFormat],
      ['briefcase', 'Kinh nghiệm', experience],
      ['users', 'Số lượng tuyển', job.vacancies],
      ['user', 'Giới tính', job.gender],
      ['calendar', 'Độ tuổi', job.ageRequirement],
      ['clock', 'Giờ làm việc', job.workingHours],
      ['calendar', 'Ngày làm việc', job.workingDays],
      ['building', 'Lĩnh vực', job.industry],
    ];
    return rows
      .filter(([, , value]) => value !== null && value !== undefined && `${value}`.trim() !== '')
      .map(([icon, label, value]) => ({ icon, label, value: `${value}`.trim() }));
  });

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((params) => {
        this.id = params.get('id') ?? '';
        this.load();
      });
  }

  load(): void {
    this.request?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.request = this.api.getJob(this.id).subscribe({
      next: (job) => {
        this.job.set(job);
        this.loading.set(false);
      },
      error: (failure: { status?: number }) => {
        this.failure.set(describeError(failure));
        this.job.set(null);
        this.loading.set(false);
        this.error.set(failure?.status === 404 ? 'notFound' : 'failed');
      },
    });
  }

  back(): void {
    this.location.back();
  }
}
