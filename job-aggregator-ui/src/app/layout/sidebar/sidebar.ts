import { Component, computed, inject, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/auth/services/auth.service';

interface NavItem {
  label: string;
  /** SVG path data (24x24 stroke icon). */
  icon: string;
  /** Route to navigate to. Items without a link are placeholders for pages not built yet. */
  link?: string;
  exact?: boolean;
  adminOnly?: boolean;
}

const ICONS = {
  home: 'M3 9l9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z M9 22V12h6v10',
  scrape: 'M13 2 3 14h9l-1 8 10-12h-9l1-8z',
  saved: 'M19 21l-7-5-7 5V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2z',
  history: 'M12 6v6l4 2 M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z',
  profile: 'M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2 M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8z',
  tracking: 'M9 11l3 3L22 4 M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11',
  admin: 'M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z',
  help: 'M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3 M12 17h.01',
} as const;

@Component({
  selector: 'app-sidebar',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss',
})
export class SidebarComponent {
  readonly auth = inject(AuthService);
  readonly signingOut = input(false);
  readonly logout = output<void>();

  private readonly allItems: NavItem[] = [
    { label: 'Trang chủ', icon: ICONS.home, link: '/', exact: true },
    { label: 'Cào dữ liệu', icon: ICONS.scrape, link: '/scrape' },
    { label: 'Tin tôi đã cào', icon: ICONS.saved, link: '/my-scraped-jobs' },
    { label: 'Lịch sử cào', icon: ICONS.history, link: '/history' },
    { label: 'Hồ sơ tìm việc', icon: ICONS.profile, link: '/account/profile' },
    { label: 'Theo dõi ứng tuyển', icon: ICONS.tracking },
    { label: 'Quản trị', icon: ICONS.admin, link: '/admin', adminOnly: true },
    { label: 'Trợ giúp', icon: ICONS.help },
  ];

  readonly items = computed(() =>
    this.allItems.filter((item) => !item.adminOnly || this.auth.isAdmin()),
  );

  get displayName(): string {
    return this.auth.user()?.displayName || this.auth.email() || 'Tài khoản';
  }

  get initials(): string {
    const parts = this.displayName.split(/[\s@._-]+/).filter(Boolean);
    const first = parts[0] ?? '?';
    const letters = parts.length > 1 ? first[0] + parts[parts.length - 1][0] : first.slice(0, 2);
    return letters.toUpperCase();
  }
  get planLabel(): string {
    return this.auth.isAdmin() ? 'Admin' : (this.auth.user()?.plan ?? 'Free');
  }

  get showUpgrade(): boolean {
    return !this.auth.isAdmin() && this.auth.user()?.plan !== 'Pro';
  }

  get limits() {
    return this.auth.user()?.limits;
  }
}
