import { Component, DestroyRef, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../core/auth/services/auth.service';
import { IconComponent } from '../../shared/components/icon/icon';
import { UserAvatarComponent } from '../../shared/components/user-avatar/user-avatar';
import { NotificationsComponent } from '../notifications/notifications';
import { ThemeToggleComponent } from '../theme-toggle/theme-toggle';

const PAGE_TITLES: Record<string, string> = {
  '': 'Trang chủ',
  scrape: 'Lấy tin mới',
  'my-scraped-jobs': 'Tin tôi đã lấy',
  history: 'Lịch sử lấy tin',
  jobs: 'Chi tiết việc làm',
  account: 'Tài khoản',
  usage: 'Sử dụng',
  profile: 'Hồ sơ tìm việc',
  admin: 'Quản trị',
};

@Component({
  selector: 'app-topbar',
  imports: [
    IconComponent,
    NotificationsComponent,
    RouterLink,
    ThemeToggleComponent,
    UserAvatarComponent,
  ],
  templateUrl: './topbar.html',
  styleUrl: './topbar.scss',
  host: { '(document:keydown)': 'focusSearchOnShortcut($event)' },
})
export class TopbarComponent {
  private readonly router = inject(Router);
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('q');
  readonly auth = inject(AuthService);
  readonly pageTitle = signal(this.titleFor(this.router.url));
  readonly shortcut = /Mac|iPhone|iPad/.test(navigator.userAgent) ? '⌘ K' : 'Ctrl K';

  constructor() {
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((event) => this.pageTitle.set(this.titleFor(event.urlAfterRedirects)));
  }

  get displayName(): string {
    return this.auth.user()?.displayName || this.auth.email() || '';
  }

  search(value: string): void {
    const q = value.trim();
    void this.router.navigate(['/'], { queryParams: q ? { q } : {} });
  }

  focusSearchOnShortcut(event: KeyboardEvent): void {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      this.searchInput()?.nativeElement.focus();
    }
  }

  private titleFor(url: string): string {
    const segment = url.split(/[?#]/)[0].split('/').filter(Boolean)[0] ?? '';
    return PAGE_TITLES[segment] ?? '';
  }
}
