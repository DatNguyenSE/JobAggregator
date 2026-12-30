import { ConfirmService } from '../../../../core/ui/confirm.service';
import { AlertComponent } from '../../../../shared/components/alert/alert';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AppError } from '../../../../core/errors/app-error';
import { IconComponent } from '../../../../shared/components/icon/icon';
import {
  APPLY_NEEDS,
  APPLY_SETTINGS_LINK,
  ApplyNeed,
  ApplyPreview,
  ApplyService,
  formatBytes,
} from '../../services/apply.service';

/**
 * A compose window shaped like Gmail's: From, To, Subject, the letter and the CV as an attachment chip. It opens
 * filled in from the post and the user's settings; every field can be edited, and nothing is sent until "Gửi".
 */
@Component({
  selector: 'app-apply-compose',
  imports: [AlertComponent, IconComponent, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './apply-compose.html',
  styleUrl: './apply-compose.scss',
})
export class ApplyComposeComponent implements OnInit {
  private readonly confirm = inject(ConfirmService);
  private readonly api = inject(ApplyService);
  private request?: Subscription;
  private closeTimer?: ReturnType<typeof setTimeout>;

  readonly jobId = input.required<string>();
  /** Shown under the dialog title so the user sees which post this letter is for. */
  readonly jobTitle = input<string | null | undefined>(null);
  readonly employer = input<string | null | undefined>(null);
  readonly closed = output<void>();
  /** The application went out; the job is now marked applied on the server. */
  readonly sent = output<void>();

  readonly loading = signal(true);
  readonly loadError = signal('');
  readonly preview = signal<ApplyPreview | null>(null);
  readonly missing = signal<ApplyNeed[]>([]);
  readonly to = signal('');
  readonly subject = signal('');
  readonly body = signal('');
  readonly sending = signal(false);
  readonly done = signal(false);
  readonly error = signal('');
  readonly fieldErrors = signal<Record<string, string>>({});
  readonly needs = APPLY_NEEDS;
  readonly settings = APPLY_SETTINGS_LINK;
  readonly formatBytes = formatBytes;

  readonly blocking = computed(() => this.missing().filter((need) => APPLY_NEEDS[need].blocks));
  readonly dirty = computed(() => {
    const preview = this.preview();
    return (
      !!preview &&
      (this.to() !== (preview.to ?? '') ||
        this.subject() !== preview.subject ||
        this.body() !== preview.body)
    );
  });
  readonly canSend = computed(
    () =>
      !this.loading() &&
      !this.sending() &&
      !this.done() &&
      this.blocking().length === 0 &&
      this.to().trim() !== '' &&
      this.subject().trim() !== '' &&
      this.body().trim() !== '',
  );
  readonly limitReached = computed(() => {
    const preview = this.preview();
    return !!preview && preview.sentToday >= preview.dailyLimit;
  });

  constructor() {
    // The page behind a modal dialog does not scroll.
    const body = inject(DOCUMENT).body;
    const overflow = body.style.overflow;
    body.style.overflow = 'hidden';
    inject(DestroyRef).onDestroy(() => {
      body.style.overflow = overflow;
      this.request?.unsubscribe();
      clearTimeout(this.closeTimer);
    });
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.loadError.set('');
    this.request?.unsubscribe();
    this.request = this.api.preview(this.jobId()).subscribe({
      next: (preview) => {
        this.preview.set(preview);
        this.missing.set(preview.missing);
        this.to.set(preview.to ?? '');
        this.subject.set(preview.subject);
        this.body.set(preview.body);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
        this.loadError.set('Không soạn được thư. Vui lòng thử lại.');
      },
    });
  }

  send(): void {
    if (!this.canSend()) return;
    this.sending.set(true);
    this.error.set('');
    this.fieldErrors.set({});
    this.request = this.api
      .send(this.jobId(), { to: this.to().trim(), subject: this.subject(), body: this.body() })
      .subscribe({
        next: () => {
          this.sending.set(false);
          this.done.set(true);
          this.sent.emit();
          this.closeTimer = setTimeout(() => this.closed.emit(), 2500);
        },
        error: (error: unknown) => {
          this.sending.set(false);
          if (error instanceof AppError && error.fieldErrors) {
            this.fieldErrors.set(
              Object.fromEntries(
                Object.entries(error.fieldErrors).map(([key, messages]) => [
                  key,
                  messages[0] ?? '',
                ]),
              ),
            );
            this.error.set('Kiểm tra lại các ô được đánh dấu.');
            return;
          }
          this.error.set(
            error instanceof AppError ? error.message : 'Không gửi được thư. Vui lòng thử lại.',
          );
          // A setting changed meanwhile (e.g. Gmail needs reconnecting): show what is missing, keep the edits.
          if (
            error instanceof AppError &&
            ['apply_not_ready', 'gmail_reconnect'].includes(error.code ?? '')
          )
            this.refreshMissing();
        },
      });
  }

  async close(): Promise<void> {
    if (this.sending()) return;
    if (
      this.dirty() &&
      !this.done() &&
      !(await this.confirm.ask({
        title: 'Bỏ thư đang soạn?',
        message: 'Nội dung bạn vừa nhập sẽ không được lưu lại.',
        confirmLabel: 'Bỏ thư',
        cancelLabel: 'Tiếp tục soạn',
        danger: true,
      }))
    )
      return;
    this.closed.emit();
  }

  onKey(event: KeyboardEvent): void {
    event.stopPropagation();
    if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
      event.preventDefault();
      this.send();
    } else if (event.key === 'Escape') {
      event.preventDefault();
      this.close();
    }
  }

  private refreshMissing(): void {
    this.api.preview(this.jobId()).subscribe({
      next: (preview) => this.missing.set(preview.missing),
      error: () => undefined,
    });
  }
}
