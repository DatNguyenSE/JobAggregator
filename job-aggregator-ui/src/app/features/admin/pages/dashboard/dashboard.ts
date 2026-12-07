import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { IconComponent, IconName } from '../../../../shared/components/icon/icon';

interface AdminTab {
  label: string;
  icon: IconName;
  link: string;
  exact: boolean;
}

/** Admin shell: page header and tab bar. Each tab is a child route rendered in the outlet. */
@Component({
  selector: 'app-admin-dashboard',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconComponent],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class AdminDashboard {
  readonly tabs: readonly AdminTab[] = [
    { label: 'Tổng quan', icon: 'layoutDashboard', link: '/admin', exact: true },
    { label: 'Người dùng & gói', icon: 'users', link: '/admin/users', exact: false },
    { label: 'Nguồn dữ liệu', icon: 'layers', link: '/admin/sources', exact: false },
    { label: 'Thời hạn tin', icon: 'sliders', link: '/admin/settings', exact: false },
  ];
}
