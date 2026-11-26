import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../../config/api.config';
import { AppError } from '../../errors/app-error';
import { CognitoClient } from './cognito-client.service';

interface PendingLink {
  ticket: string;
  expiresAt: string;
  email: string;
}
@Injectable({ providedIn: 'root' })
export class AccountLinkService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(API_BASE_URL);
  private readonly client = inject(CognitoClient);
  private readonly key = 'job-aggregator.pending-account-link';
  pending(): PendingLink | null {
    try {
      const value: PendingLink = JSON.parse(sessionStorage.getItem(this.key) ?? 'null');
      if (
        value &&
        typeof value.ticket === 'string' &&
        /^[A-F0-9]{64}$/.test(value.ticket) &&
        typeof value.email === 'string' &&
        Date.parse(value.expiresAt) > Date.now()
      )
        return value;
    } catch {
      /* A missing or damaged browser entry is not a usable link request. */
    }
    this.clear();
    return null;
  }
  clear(): void {
    try {
      sessionStorage.removeItem(this.key);
    } catch {
      /* Storage may be unavailable. */
    }
  }
  status() {
    return firstValueFrom(
      this.http.get<{ googleLinked: boolean; linkedLogin: boolean }>(this.api + 'account/security'),
    );
  }
  async start(email: string): Promise<void> {
    const session = await this.client.session();
    const idToken = session.tokens?.idToken?.toString();
    if (!idToken) throw new AppError('Hãy đăng nhập lại bằng email để liên kết.', 401);
    const response = await firstValueFrom(
      this.http.post<{ ticket: string; expiresAt: string }>(this.api + 'account/link/start', {
        idToken,
      }),
    );
    // Only a short-lived linking ticket is stored here; token storage remains owned by Amplify.
    sessionStorage.setItem(this.key, JSON.stringify({ ...response, email }));
  }
  async complete(): Promise<void> {
    const pending = this.pending();
    const session = await this.client.session();
    const idToken = session.tokens?.idToken?.toString();
    if (!pending || !idToken)
      throw new AppError('Yêu cầu liên kết đã hết hạn. Hãy bắt đầu lại từ tài khoản email.');
    await firstValueFrom(
      this.http.post(this.api + 'account/link/complete', { ticket: pending.ticket, idToken }),
    );
    this.clear();
  }
}
