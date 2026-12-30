import { AppNotice } from './core/errors/app-notice.service';
import { Component, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  NavigationCancel,
  NavigationEnd,
  NavigationError,
  Router,
  RouterOutlet,
  RouterLink,
} from '@angular/router';
import { filter, take } from 'rxjs';
import { AuthService } from './core/auth/services/auth.service';
import { ClickSoundService } from './core/sound/click-sound.service';
import { AppSkeletonComponent } from './layout/app-skeleton/app-skeleton';
import { SidebarComponent } from './layout/sidebar/sidebar';
import { ThemeToggleComponent } from './layout/theme-toggle/theme-toggle';
import { TopbarComponent } from './layout/topbar/topbar';
import { ToastHostComponent } from './layout/toast-host/toast-host';
import { ConfirmHostComponent } from './layout/confirm-host/confirm-host';
import { AlertComponent } from './shared/components/alert/alert';
import { IconComponent } from './shared/components/icon/icon';

@Component({
  selector: 'app-root',
  imports: [
    AppSkeletonComponent,
    RouterOutlet,
    RouterLink,
    SidebarComponent,
    ThemeToggleComponent,
    TopbarComponent,
    ToastHostComponent,
    ConfirmHostComponent,
    AlertComponent,
    IconComponent,
  ],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App implements OnInit {
  readonly notice = inject(AppNotice);
  readonly auth = inject(AuthService);
  private router = inject(Router);
  logoutError = '';
  signingOut = false;
  /**
   * True until the first navigation settles. The route guard waits for GET /me, which can take seconds on a
   * cold Lambda; meanwhile the app shows a skeleton of itself instead of the guest bar and an empty page.
   * The sign-in pages never wait for /me, so they start without it.
   */
  readonly booting = signal(!App.isAuthPath(location.pathname));

  constructor() {
    inject(ClickSoundService).start();
    this.router.events
      .pipe(
        filter(
          (event) =>
            event instanceof NavigationEnd ||
            event instanceof NavigationCancel ||
            event instanceof NavigationError,
        ),
        take(1),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.booting.set(false));
  }

  ngOnInit(): void {
    try {
      localStorage.removeItem('job-aggregator.dev-user');
    } catch {
      // Storage may be unavailable in a restricted browser session.
    }
  }

  /** The sign-in pages carry their own brand and theme toggle, so the guest bar is hidden there. */
  get isAuthRoute(): boolean {
    return App.isAuthPath(this.router.url.split(/[?#]/)[0]);
  }

  private static isAuthPath(path: string): boolean {
    return path === '/login' || path === '/register' || path === '/auth/callback';
  }

  reload(): void {
    location.reload();
  }
  async logout(): Promise<void> {
    this.signingOut = true;
    this.logoutError = '';
    try {
      await this.auth.logout();
      await this.router.navigateByUrl('/login');
    } catch {
      this.logoutError =
        'Kết nối bị gián đoạn trong lúc đăng xuất. Kiểm tra mạng rồi bấm Đăng xuất lần nữa.';
    } finally {
      this.signingOut = false;
    }
  }
}
