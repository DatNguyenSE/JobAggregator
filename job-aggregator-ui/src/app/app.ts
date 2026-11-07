import { AppNotice } from './core/errors/app-notice.service';
import { Component, inject } from '@angular/core';
import { Router, RouterOutlet, RouterLink } from '@angular/router';
import { AuthService } from './core/auth/services/auth.service';
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App {
  readonly notice = inject(AppNotice);
  readonly auth = inject(AuthService);
  private router = inject(Router);
  logoutError = '';
  signingOut = false;
  async logout(): Promise<void> {
    this.signingOut = true;
    this.logoutError = '';
    try {
      await this.auth.logout();
      await this.router.navigateByUrl('/login');
    } catch {
      this.logoutError = 'Không thể đăng xuất. Vui lòng thử lại.';
    } finally {
      this.signingOut = false;
    }
  }
}
