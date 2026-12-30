import { ConfirmService } from '../../../../core/ui/confirm.service';
import { AlertComponent } from '../../../../shared/components/alert/alert';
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
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { AppError } from '../../../../core/errors/app-error';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';
import { ProfileService } from '../../../profile/services/profile.service';
import {
  ApplyService,
  CvState,
  GmailStatus,
  TEMPLATE_VARIABLES,
  formatBytes,
} from '../../services/apply.service';

const TEMPLATE_MAX = 5000;
const NAME_MAX = 100;
const CV_MAX = 5 * 1024 * 1024;
const EXAMPLE_TEMPLATE = `Kính gửi Anh/Chị phụ trách tuyển dụng {{ten_cong_ty}},

Em là {{ho_ten}}. Em viết mail này để ứng tuyển vị trí {{vi_tri}} tại {{ten_cong_ty}}.

Sau khi tìm hiểu mô tả công việc và yêu cầu của vị trí, em nhận thấy kinh nghiệm và kỹ năng của mình phù hợp với những gì công ty đang tìm kiếm. Em luôn chủ động học hỏi, có tinh thần trách nhiệm và mong muốn đóng góp cho sự phát triển của đội ngũ.

CV của em được đính kèm trong thư để Anh/Chị tham khảo. Rất mong được trao đổi thêm với Anh/Chị về vị trí này.

Em xin chân thành cảm ơn Anh/Chị đã dành thời gian xem xét hồ sơ.

Trân trọng,

{{ho_ten}}`;

const GMAIL_RESULTS: Record<string, Message> = {
  connected: { text: 'Đã kết nối Gmail.', ok: true },
  denied: { text: 'Bạn đã từ chối cấp quyền. Gmail chưa được kết nối.', ok: false },
  scope: {
    text: 'Cần đánh dấu quyền "Gửi email thay bạn" trên màn hình của Google. Hãy kết nối lại.',
    ok: false,
  },
  expired: { text: 'Phiên kết nối đã hết hạn. Hãy bấm Kết nối Gmail lần nữa.', ok: false },
  failed: { text: 'Không kết nối được Gmail. Vui lòng thử lại.', ok: false },
};

interface Message {
  text: string;
  ok: boolean;
}

/** One piece of the letter preview; `sample` marks a value that comes from each post. */
interface PreviewPart {
  text: string;
  sample: boolean;
}

// Sample post used by the preview. When applying, these come from the real post.
const SAMPLE_TO = 'hr.fpt@gmail.com';
const SAMPLE_SUBJECT_PREFIX = 'Ứng tuyển vị trí thực tập sinh';
const SAMPLE_COMPANY = 'Công ty FPT';
const SAMPLE_POSITION = 'IT Support';

interface Step {
  key: string;
  label: string;
  icon: IconName;
  done: boolean;
}

/**
 * The "Ứng tuyển qua email" tab of the profile: the name, the CV, the cover letter and the Gmail permission
 * used when applying to a post that asks for an email.
 */
@Component({
  selector: 'app-apply-settings',
  imports: [AlertComponent, DatePipe, IconComponent],
  templateUrl: './apply-settings.html',
  styleUrl: './apply-settings.scss',
})
export class ApplySettingsComponent {
  private readonly confirm = inject(ConfirmService);
  private readonly api = inject(ApplyService);
  private readonly profiles = inject(ProfileService);
  private readonly auth = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);
  private readonly editor = viewChild<ElementRef<HTMLTextAreaElement>>('editor');

  readonly variables = TEMPLATE_VARIABLES;
  readonly templateMax = TEMPLATE_MAX;
  readonly nameMax = NAME_MAX;
  readonly formatBytes = formatBytes;
  readonly placeholder = 'Kính gửi Anh/Chị {{ten_cong_ty}}, tôi là {{ho_ten}}...';

  // Name
  readonly name = signal('');
  protected readonly savedName = signal('');
  readonly nameLoaded = signal(false);
  readonly nameBusy = signal(false);
  readonly nameMessage = signal<Message | null>(null);
  readonly nameDirty = computed(() => this.name().trim() !== this.savedName().trim());
  /** Used when no name is saved, so the user knows what an employer would see. */
  readonly fallbackName = computed(() => this.auth.user()?.displayName?.trim() || '');

  // CV
  readonly cv = signal<CvState | null>(null);
  readonly cvLoadFailed = signal(false);
  readonly cvBusy = signal(false);
  readonly cvError = signal('');
  readonly dragging = signal(false);
  readonly cvReady = computed(() => this.cv()?.configured === true && !this.cvLoadFailed());

  // Template
  readonly template = signal('');
  private readonly savedTemplate = signal('');
  readonly templateLoaded = signal(false);
  readonly templateBusy = signal(false);
  readonly templateMessage = signal<Message | null>(null);
  readonly templateDirty = computed(() => this.template().trim() !== this.savedTemplate().trim());
  /** The applicant's name as an employer will see it. */
  readonly previewName = computed(
    () => this.name().trim() || this.fallbackName() || 'Nguyễn Văn A',
  );
  /**
   * The template with sample values, split so the parts taken from each post (company, position) can be marked
   * as samples. The name is the user's own.
   */
  readonly sample = computed<PreviewPart[]>(() =>
    this.template()
      .split(/(\{\{\s*(?:ho_ten|ten_cong_ty|vi_tri)\s*\}\})/i)
      .filter((part) => part !== '')
      .map((part) => {
        const variable = part.replace(/[{}\s]/g, '').toLowerCase();
        if (variable === 'ho_ten') return { text: this.previewName(), sample: false };
        if (variable === 'ten_cong_ty') return { text: SAMPLE_COMPANY, sample: true };
        if (variable === 'vi_tri') return { text: SAMPLE_POSITION, sample: true };
        return { text: part, sample: false };
      }),
  );
  readonly sampleTo = SAMPLE_TO;
  readonly sampleSubjectPrefix = SAMPLE_SUBJECT_PREFIX;

  // Gmail
  readonly gmail = signal<GmailStatus | null>(null);
  readonly gmailBusy = signal(false);
  readonly gmailMessage = signal<Message | null>(null);

  /** What is ready, in the order an employer's email needs it. */
  readonly steps = computed<Step[]>(() => [
    {
      key: 'name',
      label: 'Họ tên',
      icon: 'user',
      done: !!(this.savedName().trim() || this.fallbackName()),
    },
    { key: 'cv', label: 'CV', icon: 'briefcase', done: !!this.cv()?.cv },
    { key: 'template', label: 'Thư giới thiệu', icon: 'tag', done: !!this.savedTemplate().trim() },
    {
      key: 'gmail',
      label: 'Gmail',
      icon: 'mail',
      done: !!this.gmail()?.connected && !this.gmail()?.needsReconnect,
    },
  ]);
  readonly readyCount = computed(() => this.steps().filter((step) => step.done).length);

  constructor() {
    const result = inject(ActivatedRoute).snapshot.queryParamMap.get('gmail');
    if (result && GMAIL_RESULTS[result]) {
      this.gmailMessage.set(GMAIL_RESULTS[result]);
      // Drop ?gmail= (keep ?tab=apply) so a refresh does not repeat the message.
      void this.router.navigate([], {
        queryParams: { gmail: null },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    }
    this.loadName();
    this.loadCv();
    this.loadTemplate();
    this.loadGmail();
  }

  scrollTo(key: string): void {
    document.getElementById(`apply-${key}`)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  // ── Name ──────────────────────────────────────────────────────────────
  private loadName(): void {
    this.profiles
      .load()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (response) => {
          const value = response.profile?.fullName ?? '';
          this.name.set(value);
          this.savedName.set(value);
          this.nameLoaded.set(true);
        },
        error: () => {
          this.nameLoaded.set(true);
          this.nameMessage.set({ text: 'Không tải được họ tên.', ok: false });
        },
      });
  }

  saveName(): void {
    if (this.nameBusy() || !this.nameDirty()) return;
    this.nameBusy.set(true);
    this.nameMessage.set(null);
    this.profiles
      .saveFullName(this.name().trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ fullName }) => {
          this.nameBusy.set(false);
          this.name.set(fullName ?? '');
          this.savedName.set(fullName ?? '');
          this.nameMessage.set({ text: 'Đã lưu họ tên.', ok: true });
        },
        error: (error: unknown) => {
          this.nameBusy.set(false);
          this.nameMessage.set({ text: firstError(error, 'Không lưu được họ tên.'), ok: false });
        },
      });
  }

  // ── CV ────────────────────────────────────────────────────────────────
  loadCv(): void {
    this.cvLoadFailed.set(false);
    this.cvError.set('');
    this.api
      .getCv()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (state) => this.cv.set(state),
        error: () => {
          this.cvLoadFailed.set(true);
          this.cvError.set('Không tải được thông tin CV. Kiểm tra máy chủ rồi thử lại.');
        },
      });
  }

  onCvPicked(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (file) this.upload(file);
  }

  onDragOver(event: DragEvent): void {
    if (!this.cvReady() || this.cvBusy()) return;
    event.preventDefault();
    this.dragging.set(true);
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    const file = event.dataTransfer?.files?.[0];
    if (file && this.cvReady() && !this.cvBusy()) this.upload(file);
  }

  private upload(file: File): void {
    const max = this.cv()?.maxBytes ?? CV_MAX;
    if (file.type !== 'application/pdf' && !file.name.toLowerCase().endsWith('.pdf')) {
      this.cvError.set('Chỉ nhận CV dạng PDF.');
      return;
    }
    if (file.size > max) {
      this.cvError.set(`CV tối đa ${formatBytes(max)}. Tệp này ${formatBytes(file.size)}.`);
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
          this.cvError.set(firstError(error, 'Không tải CV lên được. Vui lòng thử lại.'));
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
        error: () => {
          this.templateLoaded.set(true);
          this.templateMessage.set({ text: 'Không tải được mẫu thư.', ok: false });
        },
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

  discardTemplate(): void {
    this.template.set(this.savedTemplate());
    this.templateMessage.set(null);
  }

  saveTemplate(): void {
    if (this.templateBusy() || !this.templateDirty()) return;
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
            text: firstError(error, 'Không lưu được mẫu thư.'),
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
        // Google's consent page; it comes back to /profile?tab=apply&gmail=...
        next: ({ authorizeUrl }) => window.location.assign(authorizeUrl),
        error: (error: unknown) => {
          this.gmailBusy.set(false);
          this.gmailMessage.set({
            text: firstError(error, 'Không bắt đầu kết nối Gmail được.'),
            ok: false,
          });
        },
      });
  }

  async disconnectGmail(): Promise<void> {
    if (this.gmailBusy()) return;
    const confirmed = await this.confirm.ask({
      title: 'Ngắt kết nối Gmail?',
      message:
        'GomViec sẽ không thể gửi thư ứng tuyển thay bạn cho đến khi bạn kết nối và cấp quyền lại.',
      confirmLabel: 'Ngắt kết nối',
      cancelLabel: 'Giữ kết nối',
      danger: true,
    });
    if (!confirmed) return;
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

/** The first field message of a validation error, else the error's own message, else the fallback. */
function firstError(error: unknown, fallback: string): string {
  if (!(error instanceof AppError)) return fallback;
  const field = error.fieldErrors ? Object.values(error.fieldErrors)[0]?.[0] : undefined;
  return field ?? error.message ?? fallback;
}
