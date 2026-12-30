import { AlertComponent } from '../../../../shared/components/alert/alert';
import { ToastService } from '../../../../core/ui/toast.service';
import {
  afterNextRender,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  ViewChild,
  inject,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AdminUsersService, ManagedUser, Policy } from '../../services/admin-users.service';
import { IconComponent } from '../../../../shared/components/icon/icon';
@Component({
  selector: 'app-membership',
  imports: [AlertComponent, FormsModule, DatePipe, IconComponent],
  templateUrl: './membership.html',
  styleUrl: './membership.scss',
})
export class Membership {
  private readonly toast = inject(ToastService);
  private readonly api = inject(AdminUsersService);
  private readonly injector = inject(Injector);
  @ViewChild('planEditor') private planEditor?: ElementRef<HTMLFormElement>;
  private readonly destroyRef = inject(DestroyRef);
  users: ManagedUser[] = [];
  page = 1;
  hasMore = false;
  busy = false;
  /** Problem shown above the table; successes go to a toast instead. */
  message = '';
  selected: ManagedUser | null = null;
  plan = 'Pro';
  expires = '';
  reason = '';
  policyReason = '';
  policy: Policy | null = null;
  constructor() {
    this.load();
    this.api
      .policies()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (p) => (this.policy = p.find((x) => x.code === 'Pro') ?? null),
        error: (e) => this.error(e),
      });
  }
  load(page = 1) {
    this.busy = true;
    this.message = '';
    this.api
      .users(page)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (r) => {
          this.users = r.users;
          this.page = r.page;
          this.hasMore = r.hasMore;
          this.busy = false;
        },
        error: (e) => this.error(e),
      });
  }
  userLabel(user: ManagedUser): string {
    return user.displayName?.trim() || user.email?.split('@')[0]?.trim() || 'Tài khoản';
  }
  initials(user: ManagedUser): string {
    return this.userLabel(user).slice(0, 2).toUpperCase();
  }

  edit(user: ManagedUser) {
    this.selected = user;
    this.plan = user.subscription?.planCode ?? 'Pro';
    const expiry = user.subscription?.expiresAt ? new Date(user.subscription.expiresAt) : null;
    this.expires =
      expiry && Number.isFinite(expiry.getTime())
        ? new Date(expiry.getTime() - expiry.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
        : '';
    this.reason = '';
    this.message = '';
    this.statusSelected = null;
    afterNextRender(
      () => {
        this.planEditor?.nativeElement.scrollIntoView({ block: 'center' });
        this.planEditor?.nativeElement.querySelector('select')?.focus({ preventScroll: true });
      },
      { injector: this.injector },
    );
  }
  save() {
    if (!this.selected || this.busy) return;
    if (!this.reason.trim() || (this.plan === 'Pro' && !this.expires)) {
      this.message = 'Hãy nhập lý do và chọn ngày hết hạn gói Pro trước khi lưu.';
      return;
    }
    const expiry = this.plan === 'Pro' ? new Date(this.expires) : null;
    if (expiry && (!Number.isFinite(expiry.getTime()) || expiry.getTime() <= Date.now())) {
      this.message = 'Ngày hết hạn Pro phải nằm trong tương lai.';
      return;
    }
    const user = this.selected;
    this.busy = true;
    this.api
      .subscription(user, this.plan, expiry?.toISOString() ?? null, this.reason.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (s) => {
          user.subscription = s;
          this.selected = null;
          this.busy = false;
          this.toast.success(
            `Đã chuyển sang gói ${s.planCode}`,
            user.email || this.userLabel(user),
          );
        },
        error: (e) => this.error(e),
      });
  }
  statusSelected: ManagedUser | null = null;
  statusReason = '';

  savePolicy() {
    if (!this.policy || this.busy) return;
    if (!this.policyReason.trim()) {
      this.message = 'Hãy nhập lý do thay đổi hạn mức trước khi lưu.';
      return;
    }
    this.busy = true;
    this.api
      .policy(this.policy, this.policyReason.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (p) => {
          this.policy = p;
          this.busy = false;
          this.toast.success('Đã lưu hạn mức', 'Các lượt lấy tin tiếp theo dùng hạn mức mới.');
        },
        error: (e) => this.error(e),
      });
  }

  openStatusModal(user: ManagedUser) {
    this.selected = null;
    this.message = '';
    this.statusSelected = user;
    this.statusReason = '';
  }

  saveStatus() {
    if (!this.statusSelected || this.busy) return;
    if (!this.statusReason.trim()) {
      this.message = 'Hãy nhập lý do để lưu lại lịch sử thay đổi.';
      return;
    }
    const user = this.statusSelected;
    const targetStatus = user.status === 'Active' ? 'Suspended' : 'Active';
    this.busy = true;
    this.api
      .changeStatus(user.id, targetStatus, this.statusReason.trim())
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (res) => {
          Object.assign(user, res.user);
          this.statusSelected = null;
          this.busy = false;
          this.toast.success(
            user.status === 'Suspended' ? 'Đã khoá tài khoản' : 'Đã mở khoá tài khoản',
            user.email || this.userLabel(user),
          );
        },
        error: (e) => this.handleStatusError(e, user),
      });
  }

  private handleStatusError(e: unknown, user: ManagedUser) {
    this.busy = false;
    if (typeof e === 'object' && e !== null && 'currentUser' in e && e.currentUser) {
      Object.assign(user, e.currentUser);
    }
    this.error(e);
  }

  private error(error: unknown) {
    this.busy = false;
    this.message = error instanceof Error ? error.message : 'Không thể tải dữ liệu quản trị.';
  }
}
