import { AppNotice } from './core/errors/app-notice.service';
import { Component, inject, OnInit } from '@angular/core';
import { Router, RouterOutlet, RouterLink, RouterLinkActive } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { AuthService } from './core/auth/services/auth.service';
import { environment } from '../environments/environment';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, FormsModule],
  templateUrl: './app.html',
  styleUrl: './app.scss',
})
export class App implements OnInit {
  readonly notice = inject(AppNotice);
  readonly auth = inject(AuthService);
  private router = inject(Router);
  readonly isDev = environment.devBypassAuth;
  readonly apiBaseUrl = environment.apiBaseUrl;

  backendConnected = false;
  backendError = '';
  logoutError = '';
  signingOut = false;

  selectedDevUser = localStorage.getItem('job-aggregator.dev-user') || 'admin';
  devUsers = [
    { key: 'admin', label: '👑 Dev Admin (Admin + Pro)', role: 'Admin' },
    { key: 'user-pro', label: '💼 Nguyễn Văn Pro (User Thường - Hạn mức 4 nhóm)', role: 'User' },
    { key: 'user-limited', label: '⏱️ Lê Văn Quota (User Pro - Đã dùng 2/4 nhóm)', role: 'User' },
    { key: 'user-free', label: '👤 Trần Thị Free (User Miễn Phí - Chặn cào)', role: 'User' },
  ];

  async ngOnInit(): Promise<void> {
    await this.checkBackendConnection();
  }

  async switchDevUser(userKey: string): Promise<void> {
    this.selectedDevUser = userKey;
    localStorage.setItem('job-aggregator.dev-user', userKey);
    try {
      await this.auth.restore();
      // Nếu đang ở trang /admin mà chuyển sang User thường, tự động điều hướng về /jobs
      if (!this.auth.isAdmin() && this.router.url.startsWith('/admin')) {
        await this.router.navigateByUrl('/jobs');
      }
    } catch (e: unknown) {
      console.warn('Failed to switch user:', e);
    }
  }

  async checkBackendConnection(): Promise<void> {
    this.backendError = '';
    try {
      const success = await this.auth.restore();
      this.backendConnected = success;
      if (!success && !this.isDev) {
        // Not authenticated in production mode
      }
    } catch (e: unknown) {
      console.warn('Backend connection check error:', e);
      this.backendConnected = false;
      this.backendError = `Chưa thể kết nối tới Backend Localhost (${this.apiBaseUrl}). Hãy kiểm tra xem backend .NET đã chạy chưa.`;
    }
  }

  async logout(): Promise<void> {
    this.signingOut = true;
    this.logoutError = '';
    try {
      await this.auth.logout();
      await this.router.navigateByUrl('/login');
    } catch {
      this.logoutError = 'Không thể đăng xuất. Vui lòng thử lại.';
    } finally {
      this.signingOut = false;
    }
  }
}
