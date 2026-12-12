import { Component, inject } from '@angular/core';
import { ThemeService } from '../../core/theme/theme.service';
import { IconComponent } from '../../shared/components/icon/icon';

@Component({
  selector: 'app-theme-toggle',
  imports: [IconComponent],
  template: `
    <button
      type="button"
      class="icon-btn"
      (click)="theme.toggle($any($event.currentTarget))"
      [attr.aria-pressed]="theme.theme() === 'dark'"
      [attr.aria-label]="
        theme.theme() === 'dark' ? 'Chuyển sang giao diện sáng' : 'Chuyển sang giao diện tối'
      "
    >
      <app-icon [name]="theme.theme() === 'dark' ? 'sun' : 'moon'" [size]="18" />
    </button>
  `,
  styleUrl: '../icon-button.scss',
})
export class ThemeToggleComponent {
  readonly theme = inject(ThemeService);
}
