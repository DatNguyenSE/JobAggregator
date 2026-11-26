import { Component, computed, inject, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/auth/services/auth.service';
import { IconComponent, IconName } from '../../shared/components/icon/icon';

interface NavItem {
  label: string;
  icon: IconName;
  /** Items without a link are placeholders for pages that are not built yet. */
  link?: string;
  exact?: boolean;
  adminOnly?: boolean;
}

@Component({
  selector: 'app-sidebar',
  imports: [IconComponent, RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss',
})
export class SidebarComponent {
  readonly auth = inject(AuthService);
  readonly signingOut = input(false);
  readonly logout = output<void>();

  private readonly allItems: NavItem[] = [
    { label: 'Trang chủ', icon: 'home', link: '/', exact: true },
    { label: 'Cào dữ liệu', icon: 'zap', link: '/scrape' },
    { label: 'Tin tôi đã cào', icon: 'bookmark', link: '/my-scraped-jobs' },
    { label: 'Lịch sử cào', icon: 'history', link: '/history' },
    { label: 'Hồ sơ tìm việc', icon: 'user', link: '/account/profile' },
    { label: 'Theo dõi ứng tuyển', icon: 'tracking' },
    { label: 'Quản trị', icon: 'shield', link: '/admin', adminOnly: true },
    { label: 'Trợ giúp', icon: 'help' },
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
