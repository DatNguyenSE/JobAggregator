import { TotpQrComponent } from '../../components/totp-qr/totp-qr';
import { OtpInputComponent } from '../../components/otp-input/otp-input';
import { AccountLinkService } from '../../../../core/auth/services/account-link.service';
import { AppError } from '../../../../core/errors/app-error';
import { Component, inject, OnInit, OnDestroy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { CognitoClient, SignInStep } from '../../../../core/auth/services/cognito-client.service';
import { authErrorMessage } from '../../../../core/auth/auth-error';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { ThemeToggleComponent } from '../../../../layout/theme-toggle/theme-toggle';
import { GoogleLogoComponent } from '../../../../shared/components/google-logo/google-logo';
import { IconComponent } from '../../../../shared/components/icon/icon';
import { LogoLoaderComponent } from '../../../../shared/components/logo-loader/logo-loader';
import { AlertComponent } from '../../../../shared/components/alert/alert';
import { StatePanelComponent } from '../../../../shared/components/state-panel/state-panel';
import { describeError, describeMessage, ErrorView } from '../../../../core/errors/error-view';

type Mode =
  | 'login'
  | 'signup'
  | 'verify'
  | 'forgot'
  | 'reset'
  | 'challenge'
  | 'newPassword'
  | 'callback'
  | 'mfaSelection'
  | 'totpSetup'
  | 'emailSetup';
@Component({
  selector: 'app-login',
  imports: [
    FormsModule,
    TotpQrComponent,
    OtpInputComponent,
    IconComponent,
    GoogleLogoComponent,
    ThemeToggleComponent,
    LogoLoaderComponent,
    AlertComponent,
    StatePanelComponent,
  ],
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class LoginComponent implements OnInit, OnDestroy {
  readonly auth = inject(AuthService);
  private readonly client = inject(CognitoClient);
  private readonly links = inject(AccountLinkService);
  private router = inject(Router);
  private route = inject(ActivatedRoute);
  mode: Mode = 'login';
  email = '';
  password = '';
  code = '';
  showPassword = false;
  busy = false;
  error = '';
  message = '';
  sessionRetry = false;
  /** The error behind a failed session check, kept so the retry screen can explain it. */
  private lastError: unknown = null;
  googleLinkRequired = false;
  sharedSecret = '';
  setupUri = '';
  mfaOptions: string[] = [];
  selectedMfa = '';
  setupEmail = '';
  ngOnDestroy(): void {
    this.setupUri = '';
    this.sharedSecret = '';
    this.password = '';
    this.code = '';
  }
  get title(): string {
    return {
      login: 'Chào mừng trở lại',
      signup: 'Tạo tài khoản',
      verify: 'Xác minh email',
      forgot: 'Quên mật khẩu?',
      reset: 'Đặt mật khẩu mới',
      challenge: 'Xác thực hai bước',
      newPassword: 'Đổi mật khẩu lần đầu',
      callback: 'Đang đăng nhập',
      mfaSelection: 'Chọn phương thức xác thực',
      totpSetup: 'Thiết lập ứng dụng xác thực',
      emailSetup: 'Thiết lập email xác thực',
    }[this.mode];
  }
  /** Explanation and next steps for the screen shown when the session could not be checked. */
  get retryView(): ErrorView | null {
    if (!this.sessionRetry || this.busy) return null;
    const error = this.lastError;
    if (error instanceof AppError) return describeError(error);
    return describeMessage(this.error || 'Không thể hoàn tất đăng nhập.');
  }
  get passwordField(): boolean {
    return ['login', 'signup', 'reset', 'newPassword'].includes(this.mode);
  }
  get codeField(): boolean {
    return ['verify', 'reset', 'challenge', 'totpSetup'].includes(this.mode);
  }
  get submitLabel(): string {
    return {
      login: 'Đăng nhập',
      signup: 'Tạo tài khoản',
      verify: 'Xác minh email',
      forgot: 'Gửi mã xác nhận',
      reset: 'Lưu mật khẩu mới',
      challenge: 'Xác nhận',
      newPassword: 'Lưu mật khẩu',
      callback: 'Tiếp tục',
      mfaSelection: 'Tiếp tục',
      totpSetup: 'Xác nhận thiết lập',
      emailSetup: 'Gửi mã xác nhận',
    }[this.mode];
  }
  async ngOnInit(): Promise<void> {
    await this.restoreSession();
  }
  async restoreSession(): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.mode = 'callback';
    this.error = '';
    this.sessionRetry = false;
    this.googleLinkRequired = false;
    this.lastError = null;
    try {
      if (this.links.pending()) {
        await this.router.navigateByUrl('/account/link');
        return;
      }
      // fetchAuthSession refreshes an expired access token when refresh is possible.
      if (await this.auth.restore()) {
        await this.router.navigateByUrl(this.auth.isAdmin() ? '/admin' : '/');
      } else {
        this.mode = this.route.snapshot.data['signup'] ? 'signup' : 'login';
        const sessionStatus = this.route.snapshot.queryParamMap.get('session');
        if (sessionStatus === 'expired') {
          this.message = 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.';
        } else if (sessionStatus === 'suspended') {
          this.error = 'Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.';
        }
      }
    } catch (error: unknown) {
      this.lastError = error;
      this.error = authErrorMessage(error);
      this.sessionRetry = true;
      this.googleLinkRequired = error instanceof AppError && error.code === 'google_link_required';
    } finally {
      this.busy = false;
    }
  }
  change(mode: Mode): void {
    this.setupUri = '';
    this.sharedSecret = '';
    this.mfaOptions = [];
    this.selectedMfa = '';
    this.mode = mode;
    this.sessionRetry = false;
    this.lastError = null;
    this.googleLinkRequired = false;
    this.password = '';
    this.code = '';
    this.error = '';
    this.message = '';
    this.showPassword = false;
  }
  private async finish(): Promise<void> {
    if (this.links.pending()) {
      await this.router.navigateByUrl('/account/link');
      return;
    }
    let restored: boolean;
    try {
      restored = await this.auth.restore();
    } catch (error) {
      this.mode = 'callback';
      this.sessionRetry = true;
      throw error;
    }
    if (!restored) {
      this.mode = 'login';
      throw new AppError('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.', 401);
    }
    await this.router.navigateByUrl(this.auth.isAdmin() ? '/admin' : '/');
  }
  async switchAccount(): Promise<void> {
    await this.run(async () => {
      await this.auth.logout();
      this.change('login');
    });
  }
  async google(): Promise<void> {
    await this.run(() => this.client.google());
  }
  async resend(): Promise<void> {
    await this.run(async () => {
      await this.client.resendSignUpCode({ username: this.email.trim() });
      this.message = 'Đã gửi lại mã xác minh.';
    });
  }
  async submit(): Promise<void> {
    await this.run(async () => {
      const username = this.email.trim();
      if (this.mode === 'login') {
        try {
          const result = await this.client.signIn({ username, password: this.password });
          this.password = '';
          await this.handleStep(result.nextStep, result.isSignedIn);
        } catch (error) {
          if (error instanceof Error && error.name === 'UserAlreadyAuthenticatedException') {
            this.password = '';
            await this.finish();
          } else {
            throw error;
          }
        }
      } else if (this.mode === 'signup') {
        await this.client.signUp({
          username,
          password: this.password,
          options: { userAttributes: { email: username } },
        });
        this.change('verify');
        this.message = 'Nhập mã được gửi tới email của bạn.';
      } else if (this.mode === 'verify') {
        await this.client.confirmSignUp({ username, confirmationCode: this.code.trim() });
        this.change('login');
        this.message = 'Email đã được xác minh. Bạn có thể đăng nhập.';
      } else if (this.mode === 'forgot') {
        await this.client.resetPassword({ username });
        this.change('reset');
        this.message = 'Nếu tài khoản hợp lệ, mã xác nhận sẽ được gửi qua email.';
      } else if (this.mode === 'reset') {
        await this.client.confirmResetPassword({
          username,
          confirmationCode: this.code.trim(),
          newPassword: this.password,
        });
        this.change('login');
        this.message = 'Đã đổi mật khẩu. Hãy đăng nhập lại.';
      } else if (
        ['challenge', 'newPassword', 'totpSetup', 'mfaSelection', 'emailSetup'].includes(this.mode)
      ) {
        const result = await this.client.confirmSignIn({
          challengeResponse:
            this.mode === 'newPassword'
              ? this.password
              : this.mode === 'mfaSelection'
                ? this.selectedMfa
                : this.mode === 'emailSetup'
                  ? this.setupEmail.trim()
                  : this.code.trim(),
        });
        this.password = '';
        this.code = '';
        await this.handleStep(result.nextStep, result.isSignedIn);
      }
    });
  }
  private async handleStep(next: SignInStep, signedIn: boolean): Promise<void> {
    if (signedIn) {
      this.setupUri = '';
      this.sharedSecret = '';
      return this.finish();
    }
    const step = next.signInStep;
    if (next.signInStep === 'CONTINUE_SIGN_IN_WITH_TOTP_SETUP') {
      this.change('totpSetup');
      this.sharedSecret = next.totpSetupDetails.sharedSecret;
      this.setupUri = next.totpSetupDetails
        .getSetupUri('JobAggregator', this.email.trim() || undefined)
        .toString();
      return;
    }
    if (
      next.signInStep === 'CONTINUE_SIGN_IN_WITH_MFA_SELECTION' ||
      next.signInStep === 'CONTINUE_SIGN_IN_WITH_MFA_SETUP_SELECTION'
    ) {
      this.change('mfaSelection');
      this.mfaOptions = next.allowedMFATypes ?? [];
      this.selectedMfa = this.mfaOptions[0] ?? '';
      if (!this.selectedMfa)
        throw new AppError('Chưa có phương thức MFA khả dụng. Vui lòng liên hệ quản trị viên.');
      return;
    }
    if (next.signInStep === 'CONTINUE_SIGN_IN_WITH_EMAIL_SETUP') {
      this.change('emailSetup');
      return;
    }
    if (step === 'CONFIRM_SIGN_UP') {
      this.change('verify');
      return;
    }
    if (step === 'RESET_PASSWORD') {
      this.change('forgot');
      return;
    }
    if (step === 'CONFIRM_SIGN_IN_WITH_NEW_PASSWORD_REQUIRED') {
      this.change('newPassword');
      return;
    }
    if (
      [
        'CONFIRM_SIGN_IN_WITH_TOTP_CODE',
        'CONFIRM_SIGN_IN_WITH_SMS_CODE',
        'CONFIRM_SIGN_IN_WITH_EMAIL_CODE',
      ].includes(step)
    ) {
      this.change('challenge');
      return;
    }
    throw new AppError(
      'Tài khoản yêu cầu bước xác thực chưa được hỗ trợ trên giao diện này. Vui lòng liên hệ quản trị viên.',
    );
  }
  private async run(action: () => Promise<unknown>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.error = '';
    this.message = '';
    try {
      await action();
    } catch (error: unknown) {
      this.lastError = error;
      this.error = authErrorMessage(error);
    } finally {
      this.busy = false;
    }
  }
}
