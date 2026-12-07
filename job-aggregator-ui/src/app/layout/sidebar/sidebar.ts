import { Component, DestroyRef, ElementRef, computed, effect, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from '../../core/auth/services/auth.service';
import { IconComponent, IconName } from '../../shared/components/icon/icon';

interface NavChild {
  label: string;
  link: string;
  brand: 'facebook' | 'vieclam24h';
}

interface NavItem {
  label: string;
  icon: IconName;
  /** Items without a link are placeholders for pages that are not built yet. */
  link?: string;
  exact?: boolean;
  adminOnly?: boolean;
  /** Items with children open a submenu instead of navigating. */
  children?: NavChild[];
}

@Component({
  selector: 'app-sidebar',
  imports: [IconComponent, RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss',
  host: {
    '[class.collapsed]': 'collapsed()',
    '(document:click)': 'closeOnOutsideClick($event)',
    '(document:keydown.escape)': 'closeMenu()',
  },
})
export class SidebarComponent {
  readonly auth = inject(AuthService);
  readonly signingOut = input(false);
  readonly logout = output<void>();
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The account menu above the user card; opens only when the user card is clicked. */
  readonly menuOpen = signal(false);

  private readonly router = inject(Router);
  private static readonly COLLAPSED_KEY = 'gomviec.sidebar-collapsed';

  /** Icon-only mode. The choice is remembered between visits. */
  readonly collapsed = signal(SidebarComponent.readCollapsed());
  readonly scrapeOpen = signal(this.router.url.startsWith('/scrape'));
  readonly scrapeActive = signal(this.router.url.startsWith('/scrape'));

  constructor() {
    this.router.events
      .pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((event) => {
        const onScrape = event.urlAfterRedirects.startsWith('/scrape');
        this.scrapeActive.set(onScrape);
        if (onScrape) this.scrapeOpen.set(true);
      });
    effect(() => {
      const collapsed = this.collapsed();
      // The page grid reads this attribute to resize the sidebar column.
      document.documentElement.dataset['sidebar'] = collapsed ? 'collapsed' : 'expanded';
      try {
        localStorage.setItem(SidebarComponent.COLLAPSED_KEY, collapsed ? '1' : '0');
      } catch {
        // Storage may be unavailable; the choice then lasts for this visit only.
      }
    });
  }

  private static readCollapsed(): boolean {
    try {
      return localStorage.getItem(SidebarComponent.COLLAPSED_KEY) === '1';
    } catch {
      return false;
    }
  }

  private readonly allItems: NavItem[] = [
    { label: 'Trang chủ', icon: 'home', link: '/', exact: true },
    {
      label: 'Cào dữ liệu',
      icon: 'searchSparkle',
      children: [
        { label: 'Facebook', link: '/scrape/facebook', brand: 'facebook' },
        { label: 'Vieclam24h', link: '/scrape/vieclam24h', brand: 'vieclam24h' },
      ],
    },
    { label: 'Tin tôi đã cào', icon: 'bookmark', link: '/my-scraped-jobs' },
    { label: 'Lịch sử cào', icon: 'history', link: '/history' },
    { label: 'Hồ sơ tìm việc', icon: 'user', link: '/account/profile' },
    { label: 'Theo dõi ứng tuyển', icon: 'tracking' },
    { label: 'Quản trị', icon: 'shield', link: '/admin', adminOnly: true },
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

  /** Free-tier accounts have no scrape quota, so they see a plain label instead of a count. */
  get remainingGroups(): number | null {
    const limits = this.limits;
    return limits ? Math.max(0, limits.facebookGroupLimit - limits.groupsUsed) : null;
  }

  toggleCollapsed(): void {
    this.collapsed.update((value) => !value);
    this.closeMenu();
  }

  toggleScrape(): void {
    this.scrapeOpen.update((open) => !open);
  }

  toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  closeMenu(): void {
    this.menuOpen.set(false);
  }

  closeOnOutsideClick(event: Event): void {
    if (this.menuOpen() && !this.host.nativeElement.querySelector('.user-area')?.contains(event.target as Node)) {
      this.closeMenu();
    }
  }

  signOut(): void {
    this.closeMenu();
    this.logout.emit();
  }
}
