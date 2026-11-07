import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { API_BASE_URL } from '../../../core/config/api.config';
export interface Subscription {
  planCode: 'Free' | 'Pro';
  expiresAt: string | null;
  version: number;
}
export type AccountStatus = 'Active' | 'Suspended';
export type StatusActionBlockReason =
  | 'self_account'
  | 'protected_admin'
  | 'protection_check_unavailable'
  | null;

export interface AccountStatusActions {
  canSuspend: boolean;
  canActivate: boolean;
  blockedReason: StatusActionBlockReason;
}

export interface ManagedUser {
  id: string;
  displayName: string | null;
  email?: string | null;
  cognitoSub: string;
  status: AccountStatus;
  subscription: Subscription | null;
  statusActions?: AccountStatusActions;
}

export interface AccountStatusMutationResponse {
  user: ManagedUser;
}
export interface Policy {
  code: string;
  facebookGroupLimit: number;
  postsPerRun: number;
  version: number;
  scrapingEnabled: boolean;
}
@Injectable({ providedIn: 'root' })
export class AdminUsersService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL) + 'admin/';
  users(page: number) {
    return this.http.get<{ users: ManagedUser[]; page: number; hasMore: boolean }>(
      this.base + 'users',
      { params: { page } },
    );
  }
  policies() {
    return this.http.get<Policy[]>(this.base + 'policies');
  }
  subscription(user: ManagedUser, plan: string, expiresAt: string | null, reason: string) {
    return this.http.put<Subscription>(
      this.base + 'users/' + encodeURIComponent(user.id) + '/subscription',
      { plan, expiresAt, reason, version: user.subscription?.version ?? 0 },
    );
  }
  policy(policy: Policy, reason: string) {
    return this.http.put<Policy>(this.base + 'policies/pro', {
      facebookGroupLimit: policy.facebookGroupLimit,
      postsPerRun: policy.postsPerRun,
      version: policy.version,
      reason,
    });
  }
  changeStatus(id: string, status: AccountStatus, reason: string) {
    return this.http.put<AccountStatusMutationResponse>(
      this.base + 'users/' + encodeURIComponent(id) + '/status',
      { status, reason }
    );
  }
}
