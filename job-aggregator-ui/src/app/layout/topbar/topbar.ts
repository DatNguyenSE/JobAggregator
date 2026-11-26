import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../core/auth/services/auth.service';

const PAGE_TITLES: Record<string, string> = {
  '': 'Trang chủ',
  scrape: 'Cào dữ liệu',
  'my-scraped-jobs': 'Tin tôi đã cào',
  history: 'Lịch sử cào',
  account: 'Tài khoản',
  admin: 'Quản trị',
};

@Component({
  selector: 'app-topbar',
  imports: [RouterLink],
  templateUrl: './topbar.html',
  styleUrl: './topbar.scss',
})
export class TopbarComponent {
  private readonly router = inject(Router);
  readonly auth = inject(AuthService);
  readonly pageTitle = signal(this.titleFor(this.router.url));

  constructor() {
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((event) => this.pageTitle.set(this.titleFor(event.urlAfterRedirects)));
  }

  get initials(): string {
    const name = this.auth.user()?.displayName || this.auth.email() || '?';
    return name.trim().slice(0, 2).toUpperCase();
  }

  search(value: string): void {
    const q = value.trim();
    void this.router.navigate(['/'], { queryParams: q ? { q } : {} });
  }

  private titleFor(url: string): string {
    const segment = url.split(/[?#]/)[0].split('/').filter(Boolean)[0] ?? '';
    return PAGE_TITLES[segment] ?? '';
  }
}
