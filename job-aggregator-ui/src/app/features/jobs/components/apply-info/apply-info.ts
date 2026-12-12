import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { ApplyComposeComponent } from '../../../apply/components/apply-compose/apply-compose';
import { JobPost } from '../../models/job.model';
import {
  applySourceUrl,
  hasApplyInfo,
  phoneNumbers,
  subjectParts,
  zaloUrl,
} from '../../utils/apply-contact';

/**
 * "Cách ứng tuyển": the email, required subject, note and phone numbers a post gives, each one click away.
 * A phone number gets a call link and a Zalo link, since recruiters usually mean the same number for both.
 * Vieclam24h jobs are applied for on the source site.
 */
@Component({
  selector: 'app-apply-info',
  imports: [IconComponent, ApplyComposeComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './apply-info.html',
  styleUrl: './apply-info.scss',
})
export class ApplyInfoComponent {
  readonly job = input.required<JobPost>();
  /** An application email went out for this job. */
  readonly applied = output<void>();
  /** The Gmail-like compose window is open. */
  readonly composing = signal(false);

  openCompose(event: Event): void {
    event.stopPropagation();
    this.composing.set(true);
  }

  readonly email = computed(() => this.job().contactEmail?.trim() || null);
  readonly subject = computed(() => subjectParts(this.job().applySubject));
  readonly note = computed(() => this.job().applyNote?.trim() || null);
  readonly phones = computed(() => phoneNumbers(this.job().contactPhone));
  /** The phone text as written when no number could be read from it. */
  readonly rawPhone = computed(() =>
    this.phones().length ? null : this.job().contactPhone?.trim() || null,
  );
  readonly sourceUrl = computed(() => applySourceUrl(this.job()));
  readonly hasAny = computed(() => hasApplyInfo(this.job()));
  /** Which value was just copied, to show "Đã chép" next to it for a moment. */
  readonly copied = signal<'email' | 'subject' | null>(null);
  protected readonly zaloUrl = zaloUrl;
  private timer?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  copy(what: 'email' | 'subject', event: Event): void {
    event.stopPropagation();
    const text =
      what === 'email'
        ? (this.email() ?? '')
        : this.subject()
            .map((part) => part.text)
            .join('');
    if (!text || !navigator.clipboard) return;
    navigator.clipboard.writeText(text).then(
      () => {
        this.copied.set(what);
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.copied.set(null), 2000);
      },
      // Copying is a convenience; the value is still shown on screen.
      () => undefined,
    );
  }
}
