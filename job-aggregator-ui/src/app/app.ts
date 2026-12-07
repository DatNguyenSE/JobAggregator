import { AppNotice } from './core/errors/app-notice.service';
import { Component, inject, OnInit } from '@angular/core';
import { Router, RouterOutlet, RouterLink } from '@angular/router';
import { AuthService } from './core/auth/services/auth.service';
import { SidebarComponent } from './layout/sidebar/sidebar';
import { ThemeToggleComponent } from './layout/theme-toggle/theme-toggle';
import { TopbarComponent } from './layout/topbar/topbar';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, SidebarComponent, ThemeToggleComponent, TopbarComponent],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App implements OnInit {
  readonly notice = inject(AppNotice);
  readonly auth = inject(AuthService);
  private router = inject(Router);
  logoutError = '';
  signingOut = false;

  ngOnInit(): void {
    try {
      localStorage.removeItem('job-aggregator.dev-user');
    } catch {
      // Storage may be unavailable in a restricted browser session.
    }
  }

  /** The sign-in pages carry their own brand and theme toggle, so the guest bar is hidden there. */
  get isAuthRoute(): boolean {
    const path = this.router.url.split(/[?#]/)[0];
    return path === '/login' || path === '/register' || path === '/auth/callback';
  }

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
