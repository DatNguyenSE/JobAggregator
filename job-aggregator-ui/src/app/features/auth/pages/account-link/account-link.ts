import { Component, inject, OnInit } from '@angular/core';
import { Router } from '@angular/router';
import { CognitoClient } from '../../../../core/auth/services/cognito-client.service';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { AccountLinkService } from '../../../../core/auth/services/account-link.service';
import { authErrorMessage } from '../../../../core/auth/auth-error';

@Component({
  selector: 'app-account-link',
  templateUrl: './account-link.html',
  styleUrl: '../account-security/account-security.scss',
})
export class AccountLinkPage implements OnInit {
  private readonly client = inject(CognitoClient);
  private readonly auth = inject(AuthService);
  private readonly links = inject(AccountLinkService);
  private readonly router = inject(Router);
  targetEmail = this.links.pending()?.email ?? '';
  googleEmail = '';
  ready = false;
  busy = false;
  error = '';
  async ngOnInit(): Promise<void> {
    await this.load();
  }
  async load(): Promise<void> {
    await this.run(async () => {
      this.ready = false;
      if (!this.links.pending()) {
        this.error = 'Yêu cầu liên kết đã hết hạn. Hãy bắt đầu lại từ tài khoản email.';
        return;
      }
      const session = await this.client.session();
      if (!session.tokens?.idToken?.payload['identities']) {
        this.error = 'Chưa hoàn tất đăng nhập Google. Hãy đăng nhập Google để tiếp tục.';
        return;
      }
      this.googleEmail = String(session.tokens.idToken.payload['email'] ?? 'Google');
      this.ready = true;
    });
  }
  async google(): Promise<void> {
    await this.run(async () => {
      if (!this.links.pending()) {
        this.error = 'Yêu cầu đã hết hạn. Hãy hủy và bắt đầu lại.';
        return;
      }
      await this.auth.logout();
      await this.client.google();
    });
  }
  async confirm(): Promise<void> {
    await this.run(async () => {
      await this.links.complete();
      this.auth.clear();
      await this.router.navigateByUrl('/login');
    });
  }
  async cancel(): Promise<void> {
    await this.run(async () => {
      this.links.clear();
      await this.auth.logout();
      await this.router.navigateByUrl('/login');
    });
  }
  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.error = '';
    try {
      await action();
    } catch (error) {
      this.error = authErrorMessage(error);
    } finally {
      this.busy = false;
    }
  }
}
