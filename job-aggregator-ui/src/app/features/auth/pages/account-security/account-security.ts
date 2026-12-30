import { AlertComponent } from '../../../../shared/components/alert/alert';
import { TotpQrComponent } from '../../components/totp-qr/totp-qr';
import { Component, inject, OnDestroy, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CognitoClient } from '../../../../core/auth/services/cognito-client.service';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { AccountLinkService } from '../../../../core/auth/services/account-link.service';
import { ClickSoundService } from '../../../../core/sound/click-sound.service';
import { authErrorMessage } from '../../../../core/auth/auth-error';
import { OtpInputComponent } from '../../components/otp-input/otp-input';

@Component({
  selector: 'app-account-security',
  imports: [AlertComponent, FormsModule, TotpQrComponent, OtpInputComponent],
  templateUrl: './account-security.html',
  styleUrl: './account-security.scss',
})
export class AccountSecurityPage implements OnInit, OnDestroy {
  readonly auth = inject(AuthService);
  readonly sound = inject(ClickSoundService);
  private readonly client = inject(CognitoClient);
  private readonly links = inject(AccountLinkService);
  busy = false;
  loaded = false;
  error = '';
  message = '';
  googleSession = false;
  googleLinked = false;
  totpEnabled = false;
  totpPreferred = false;
  verified = false;
  sharedSecret = '';
  setupUri = '';
  code = '';
  async ngOnInit(): Promise<void> {
    await this.load();
  }
  ngOnDestroy(): void {
    this.cancelSetup();
  }
  async load(): Promise<void> {
    await this.run(async () => {
      const session = await this.client.session();
      this.googleSession = !!session.tokens?.idToken?.payload['identities'];
      const status = await this.links.status();
      this.googleLinked = status.googleLinked;
      if (!this.googleSession) {
        const mfa = await this.client.mfaPreference();
        this.totpEnabled = mfa.enabled?.includes('TOTP') ?? false;
        this.totpPreferred = mfa.preferred === 'TOTP';
      }
      this.loaded = true;
    });
  }
  async setup(): Promise<void> {
    await this.run(async () => {
      const details = await this.client.setUpTOTP();
      this.sharedSecret = details.sharedSecret;
      this.setupUri = details
        .getSetupUri('JobAggregator', this.auth.email() || undefined)
        .toString();
      this.verified = false;
      this.code = '';
    });
  }
  cancelSetup(): void {
    this.setupUri = '';
    this.sharedSecret = '';
    this.code = '';
    this.verified = false;
  }
  async confirmTotp(): Promise<void> {
    await this.run(async () => {
      // If setting the preference fails, retry that step without verifying the same code again.
      if (!this.verified) {
        await this.client.verifyTOTP(this.code.trim());
        this.verified = true;
        this.code = '';
      }
      await this.client.preferTOTP();
      this.totpEnabled = true;
      this.totpPreferred = true;
      this.cancelSetup();
      this.message =
        'Đã bật ứng dụng xác thực. Lần đăng nhập bằng mật khẩu tiếp theo sẽ yêu cầu mã MFA.';
    });
  }
  async preferTotp(): Promise<void> {
    await this.run(async () => {
      await this.client.preferTOTP();
      this.totpPreferred = true;
      this.message = 'Đã chọn ứng dụng xác thực làm phương thức ưu tiên.';
    });
  }
  async linkGoogle(): Promise<void> {
    await this.run(async () => {
      await this.links.start(this.auth.email());
      await this.auth.logout();
      await this.client.google();
    });
  }
  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.error = '';
    this.message = '';
    try {
      await action();
    } catch (error) {
      this.error = authErrorMessage(error);
    } finally {
      this.busy = false;
    }
  }
}
