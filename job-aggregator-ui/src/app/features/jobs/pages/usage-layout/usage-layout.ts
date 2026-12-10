import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { IconComponent } from '../../../../shared/components/icon/icon';

/**
 * Shared frame of the two usage pages: heading, plan badge and the switch between
 * "Lượt còn lại" and "Lịch sử sử dụng". The page itself renders in the outlet.
 */
@Component({
  selector: 'app-usage-layout',
  imports: [IconComponent, RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './usage-layout.html',
  styleUrl: './usage-layout.scss',
})
export class UsageLayoutPage {
  private readonly auth = inject(AuthService);

  readonly isPro = this.auth.isPro;
  readonly planLabel = computed(() =>
    this.auth.isAdmin() ? 'Admin' : this.isPro() ? 'Pro' : 'Free',
  );
}
