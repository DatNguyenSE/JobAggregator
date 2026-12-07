import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

/** Sub-navigation shared by the account pages: profile, usage, usage history and settings. */
@Component({
  selector: 'app-account-tabs',
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="acct-tabs" aria-label="Tài khoản">
      <a routerLink="/account/profile" routerLinkActive="active">Hồ sơ</a>
      <a routerLink="/account/usage" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }"
        >Lượt còn lại</a
      >
      <a routerLink="/account/usage/history" routerLinkActive="active">Lịch sử sử dụng</a>
      <a routerLink="/account" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }"
        >Cài đặt</a
      >
    </nav>
  `,
})
export class AccountTabsComponent {}