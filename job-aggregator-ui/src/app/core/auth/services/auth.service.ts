import { REQUEST_TIMEOUT } from '../../http/request-context';
import { normalizeHttpError } from '../../errors/app-error';
import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpContext } from '@angular/common/http';
import { firstValueFrom, from, timeout } from 'rxjs';
import { API_BASE_URL } from '../../config/api.config';
import { AppError } from '../../errors/app-error';
import { AppUser } from '../app-user.model';
import { CognitoClient } from './cognito-client.service';
import { SessionState } from './session-state.service';
import { environment } from '../../../../environments/environment';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly state = inject(SessionState);
  private readonly http = inject(HttpClient);
  private readonly client = inject(CognitoClient);
  private readonly api = inject(API_BASE_URL);
  readonly user = this.state.user;
  readonly email = this.state.email;
  readonly isAdmin = this.state.isAdmin;
  private restoring?: Promise<boolean>;
  private profileCheckedAt = 0;
  private profileRevision = -1;

  restoreForNavigation(): Promise<boolean> {
    if (this.state.user() && this.profileRevision === this.state.revision &&
        Date.now() - this.profileCheckedAt < 10000) return Promise.resolve(true);
    return this.restore();
  }

  restore(): Promise<boolean> {
    if (!this.restoring) {
      this.restoring = this.loadProfile().finally(() => {
        this.restoring = undefined;
      });
    }
    return this.restoring;
  }

  private async loadProfile(): Promise<boolean> {
    const revision = this.state.revision;
    try {
      // [DEV TOGGLE] Chế độ Bypass Auth khi chạy Local
      if (environment.devBypassAuth) {
        const user = await firstValueFrom(
          this.http.get<AppUser>(this.api + 'me', {
            context: new HttpContext().set(REQUEST_TIMEOUT, 15000),
          }),
        );
        const email = user.displayName?.includes('Pro') ? 'user.pro@jobaggregator.local' 
          : user.displayName?.includes('Free') ? 'user.free@jobaggregator.local'
          : user.displayName?.includes('Quota') ? 'user.limited@jobaggregator.local'
          : 'dev.admin@jobaggregator.local';
        this.state.set(user, email);
        this.profileCheckedAt = Date.now();
        this.profileRevision = this.state.revision;
        return true;
      }

      const session = await firstValueFrom(from(this.client.session()).pipe(timeout(10000)));
      if (revision !== this.state.revision) return false;
      if (!session.tokens) {
        this.clear();
        return false;
      }
      const user = await firstValueFrom(
        this.http.get<AppUser>(this.api + 'me', {
          context: new HttpContext().set(REQUEST_TIMEOUT, 15000),
        }),
      );
      if (revision !== this.state.revision) return false;
      if (user.status !== 'Active') throw new AppError('Bạn không được phép truy cập.', 403);
      this.state.set(user, String(session.tokens.idToken?.payload['email'] ?? ''));
      this.profileCheckedAt = Date.now();
      this.profileRevision = this.state.revision;
      return true;
    } catch (error) {
      const expired = error instanceof Error &&
        ['NotAuthorizedException', 'UserUnAuthenticatedException'].includes(error.name);
      const normalized = normalizeHttpError(error);
      if (expired || normalized.status === 401) {
        if (revision === this.state.revision) this.clear();
        return false;
      }
      throw normalized;
    }
  }

  clear(): void {
    this.state.clear();
  }

  async logout(): Promise<void> {
    this.clear();
    if (!environment.devBypassAuth) {
      await this.client.signOut();
    }
  }
}
