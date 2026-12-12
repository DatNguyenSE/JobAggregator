import { DatePipe } from '@angular/common';
import {
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AppError } from '../../../../core/errors/app-error';
import { IconComponent } from '../../../../shared/components/icon/icon';
import {
  ApplyService,
  CvState,
  GmailStatus,
  TEMPLATE_VARIABLES,
  formatBytes,
} from '../../services/apply.service';

const TEMPLATE_MAX = 5000;
const EXAMPLE_TEMPLATE = `Kính gửi Anh/Chị phụ trách tuyển dụng {{ten_cong_ty}},

Tôi là {{ho_ten}}. Tôi viết thư này để ứng tuyển vị trí {{vi_tri}}.
[Giới thiệu ngắn về kinh nghiệm và kỹ năng của bạn]

CV của tôi được đính kèm trong thư. Rất mong được trao đổi thêm với Anh/Chị.

Trân trọng,
{{ho_ten}}`;

const GMAIL_RESULTS: Record<string, { text: string; ok: boolean }> = {
  connected: { text: 'Đã kết nối Gmail.', ok: true },
  denied: { text: 'Bạn đã từ chối cấp quyền. Gmail chưa được kết nối.', ok: false },
  scope: {
    text: 'Cần đánh dấu quyền "Gửi email thay bạn" trên màn hình của Google. Hãy kết nối lại.',
    ok: false,
  },
  expired: { text: 'Phiên kết nối đã hết hạn. Hãy bấm Kết nối Gmail lần nữa.', ok: false },
  failed: { text: 'Không kết nối được Gmail. Vui lòng thử lại.', ok: false },
};

/** Apply by email settings: the CV, the cover letter template and the Gmail permission. */
@Component({
  selector: 'app-apply-settings',
  imports: [DatePipe, IconComponent, RouterLink],
  templateUrl: './apply-settings.html',
  styleUrl: './apply-settings.scss',
})
export class ApplySettingsPage {
  private readonly api = inject(ApplyService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);
  private readonly editor = viewChild<ElementRef<HTMLTextAreaElement>>('editor');

  readonly variables = TEMPLATE_VARIABLES;
  readonly placeholder = 'Kính gửi Anh/Chị {{ten_cong_ty}}, tôi là {{ho_ten}}...';
  readonly templateMax = TEMPLATE_MAX;
  readonly formatBytes = formatBytes;

  // CV
  readonly cv = signal<CvState | null>(null);
  readonly cvBusy = signal(false);
  readonly cvError = signal('');

  // Template
  readonly template = signal('');
  private readonly savedTemplate = signal('');
  readonly templateLoaded = signal(false);
  readonly templateBusy = signal(false);
  readonly templateMessage = signal<{ text: string; ok: boolean } | null>(null);
  readonly templateDirty = computed(() => this.template().trim() !== this.savedTemplate().trim());
  /** The template with sample values, so the user sees what an employer will read. */
  readonly sample = computed(() =>
    this.template()
      .replace(/\{\{\s*ho_ten\s*\}\}/gi, 'Nguyễn Văn A')
      .replace(/\{\{\s*ten_cong_ty\s*\}\}/gi, 'Công ty D&J')
      .replace(/\{\{\s*vi_tri\s*\}\}/gi, 'IT Support'),
  );

  // Gmail
  readonly gmail = signal<GmailStatus | null>(null);
  readonly gmailBusy = signal(false);
  readonly gmailMessage = signal<{ text: string; ok: boolean } | null>(null);

  constructor() {
    const result = inject(ActivatedRoute).snapshot.queryParamMap.get('gmail');
    if (result && GMAIL_RESULTS[result]) {
      this.gmailMessage.set(GMAIL_RESULTS[result]);
      // Drop ?gmail= so a refresh does not repeat the message.
      void this.router.navigate([], { queryParams: { gmail: null }, replaceUrl: true });
    }
    this.loadCv();
    this.loadTemplate();
    this.loadGmail();
  }

  // ── CV ────────────────────────────────────────────────────────────────
  private loadCv(): void {
    this.api
      .getCv()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (state) => this.cv.set(state),
        error: () => this.cvError.set('Không tải được thông tin CV.'),
      });
  }

  onCvPicked(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    const max = this.cv()?.maxBytes ?? 5 * 1024 * 1024;
    if (file.type !== 'application/pdf' && !file.name.toLowerCase().endsWith('.pdf')) {
      this.cvError.set('Chỉ nhận CV dạng PDF.');
      return;
    }
    if (file.size > max) {
      this.cvError.set(`CV tối đa ${formatBytes(max)}.`);
      return;
    }
    this.cvBusy.set(true);
    this.cvError.set('');
    this.api
      .uploadCv(file)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ cv }) => {
          this.cvBusy.set(false);
          this.cv.update((state) => (state ? { ...state, cv } : state));
        },
        error: (error: unknown) => {
          this.cvBusy.set(false);
          this.cvError.set(
            error instanceof AppError && error.fieldErrors
              ? (Object.values(error.fieldErrors)[0]?.[0] ?? error.message)
              : error instanceof AppError
                ? error.message
                : 'Không tải CV lên được. Vui lòng thử lại.',
          );
        },
      });
  }

  // ── Template ──────────────────────────────────────────────────────────
  private loadTemplate(): void {
    this.api
      .getTemplate()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ body }) => {
          this.template.set(body ?? '');
          this.savedTemplate.set(body ?? '');
          this.templateLoaded.set(true);
        },
        error: () => this.templateMessage.set({ text: 'Không tải được mẫu thư.', ok: false }),
      });
  }

  useExample(): void {
    if (!this.template().trim()) this.template.set(EXAMPLE_TEMPLATE);
  }

  /** Puts a variable at the cursor, or at the end. */
  insert(token: string): void {
    const area = this.editor()?.nativeElement;
    const text = this.template();
    const start = area?.selectionStart ?? text.length;
    const end = area?.selectionEnd ?? text.length;
    const next = text.slice(0, start) + token + text.slice(end);
    if (next.length > TEMPLATE_MAX) return;
    this.template.set(next);
    queueMicrotask(() => {
      area?.focus();
      area?.setSelectionRange(start + token.length, start + token.length);
    });
  }

  saveTemplate(): void {
    if (this.templateBusy()) return;
    this.templateBusy.set(true);
    this.templateMessage.set(null);
    this.api
      .saveTemplate(this.template())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ body }) => {
          this.templateBusy.set(false);
          this.template.set(body ?? '');
          this.savedTemplate.set(body ?? '');
          this.templateMessage.set({ text: 'Đã lưu mẫu thư.', ok: true });
        },
        error: (error: unknown) => {
          this.templateBusy.set(false);
          this.templateMessage.set({
            text: error instanceof AppError ? error.message : 'Không lưu được mẫu thư.',
            ok: false,
          });
        },
      });
  }

  // ── Gmail ─────────────────────────────────────────────────────────────
  private loadGmail(): void {
    this.api
      .getGmail()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => this.gmail.set(status),
        error: () => this.gmailMessage.set({ text: 'Không tải được trạng thái Gmail.', ok: false }),
      });
  }

  connectGmail(): void {
    if (this.gmailBusy()) return;
    this.gmailBusy.set(true);
    this.gmailMessage.set(null);
    this.api
      .connectGmail()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        // Google's consent page; it comes back to /apply-settings?gmail=...
        next: ({ authorizeUrl }) => window.location.assign(authorizeUrl),
        error: (error: unknown) => {
          this.gmailBusy.set(false);
          this.gmailMessage.set({
            text: error instanceof AppError ? error.message : 'Không bắt đầu kết nối Gmail được.',
            ok: false,
          });
        },
      });
  }

  disconnectGmail(): void {
    if (
      this.gmailBusy() ||
      !window.confirm('Ngắt kết nối Gmail? Bạn sẽ cần cấp quyền lại để gửi thư.')
    )
      return;
    this.gmailBusy.set(true);
    this.api
      .disconnectGmail()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (status) => {
          this.gmailBusy.set(false);
          this.gmail.set(status);
          this.gmailMessage.set({ text: 'Đã ngắt kết nối Gmail.', ok: true });
        },
        error: () => {
          this.gmailBusy.set(false);
          this.gmailMessage.set({ text: 'Không ngắt kết nối được. Vui lòng thử lại.', ok: false });
        },
      });
  }
}
