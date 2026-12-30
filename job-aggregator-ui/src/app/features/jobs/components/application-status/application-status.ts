import { AlertComponent } from '../../../../shared/components/alert/alert';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { Subscription } from 'rxjs';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';
import { JOB_USER_STATUS_LABELS, JobUserStatus } from '../../models/job.model';
import { JobService } from '../../services/job.service';

interface StatusButton {
  value: JobUserStatus;
  label: string;
  icon: IconName;
}

/**
 * The user's own mark on a job: "Đã ứng tuyển" or "Đã từ chối". Pressing the active button clears it.
 * The change shows at once and is undone with a message if the server refuses it.
 */
@Component({
  selector: 'app-application-status',
  imports: [AlertComponent, IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './application-status.html',
  styleUrl: './application-status.scss',
})
export class ApplicationStatusComponent {
  private readonly api = inject(JobService);
  private request?: Subscription;

  readonly jobId = input.required<string>();
  /** The current mark; two-way bound so the parent can dim or relabel the job. */
  readonly status = model<JobUserStatus | null>(null);
  readonly compact = input(false);

  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly buttons: StatusButton[] = [
    { value: 'applied', label: JOB_USER_STATUS_LABELS.applied, icon: 'checkCircle' },
    { value: 'rejected', label: JOB_USER_STATUS_LABELS.rejected, icon: 'x' },
  ];

  constructor() {
    inject(DestroyRef).onDestroy(() => this.request?.unsubscribe());
  }

  protected toggle(value: JobUserStatus, event: Event): void {
    // The card header toggles the card; a mark must not.
    event.stopPropagation();
    if (this.saving()) return;
    const previous = this.status();
    const next = previous === value ? null : value;
    this.status.set(next);
    this.saving.set(true);
    this.error.set('');
    this.request = this.api.setUserStatus(this.jobId(), next).subscribe({
      next: (response) => {
        this.saving.set(false);
        this.status.set(response?.status ?? next);
      },
      error: () => {
        this.saving.set(false);
        this.status.set(previous);
        this.error.set('Không lưu được trạng thái. Vui lòng thử lại.');
      },
    });
  }
}
