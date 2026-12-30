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
  'self_account' | 'protected_admin' | 'protection_check_unavailable' | null;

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
  /** Jobs a day over all runs of one account, per source. */
  facebookJobsPerDay: number;
  vieclam24hJobsPerDay: number;
  version: number;
  /** Whether Pro accounts may start new runs. An administrator switches it off to pause scraping. */
  scrapingEnabled: boolean;
}
export interface CatalogSettings {
  id: number;
  defaultExpiryDays: number;
  /** Facebook posts older than this many days are skipped before AI extraction. */
  maxPostAgeDays: number;
  version: number;
  updatedAt: string;
}
export interface CatalogSettingsSaved extends CatalogSettings {
  /** Jobs whose estimated deadline was recalculated by this change. */
  recalculatedJobs: number;
}
/** Accounts as of now. A linked Google sign-in is not counted on its own. */
export interface OverviewAccounts {
  total: number;
  /** Accounts whose Pro plan has not expired. */
  activePro: number;
  suspended: number;
}
/** Scrape runs of every account that started in the period, by outcome. */
export interface OverviewRuns {
  total: number;
  complete: number;
  partial: number;
  failed: number;
  running: number;
}
/** Jobs stored for the first time on one Vietnam-time day (yyyy-MM-dd), per source. */
export interface OverviewDay {
  date: string;
  vieclam24h: number;
  facebook: number;
}
/** What the runs of the period cost: Apify in USD as Apify reported it, and the model's tokens. */
export interface OverviewCosts {
  apifyUsd: number;
  modelInputTokens: number;
  modelOutputTokens: number;
}
/** System-wide figures (GET /api/admin/overview?days=N); every day of the period is present. */
export interface OverviewStats {
  days: number;
  accounts: OverviewAccounts;
  runs: OverviewRuns;
  daily: OverviewDay[];
  costs: OverviewCosts;
}
@Injectable({ providedIn: 'root' })
export class AdminUsersService {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE_URL) + 'admin/';
  overview(days: number) {
    return this.http.get<OverviewStats>(this.base + 'overview', { params: { days } });
  }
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
      facebookJobsPerDay: policy.facebookJobsPerDay,
      vieclam24hJobsPerDay: policy.vieclam24hJobsPerDay,
      scrapingEnabled: policy.scrapingEnabled,
      version: policy.version,
      reason,
    });
  }
  catalogSettings() {
    return this.http.get<CatalogSettings>(this.base + 'settings/catalog');
  }
  updateCatalogSettings(
    settings: CatalogSettings,
    defaultExpiryDays: number,
    maxPostAgeDays: number,
    reason: string,
  ) {
    return this.http.put<CatalogSettingsSaved>(this.base + 'settings/catalog', {
      defaultExpiryDays,
      maxPostAgeDays,
      version: settings.version,
      reason,
    });
  }
  changeStatus(id: string, status: AccountStatus, reason: string) {
    return this.http.put<AccountStatusMutationResponse>(
      this.base + 'users/' + encodeURIComponent(id) + '/status',
      { status, reason },
    );
  }
}
