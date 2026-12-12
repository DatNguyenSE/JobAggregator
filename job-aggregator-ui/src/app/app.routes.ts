import { inject } from '@angular/core';
import { adminGuard } from './core/auth/admin.guard';
import { Router, Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'profile',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/profile/pages/profile/profile').then((m) => m.ProfilePage),
  },
  // Applying by email is a tab of the profile; keep old links (and their ?gmail= result) working.
  {
    path: 'apply-settings',
    pathMatch: 'full',
    redirectTo: ({ queryParams }) =>
      inject(Router).createUrlTree(['/profile'], { queryParams: { ...queryParams, tab: 'apply' } }),
  },
  // The profile used to be an account tab; keep old links and bookmarks working.
  { path: 'account/profile', pathMatch: 'full', redirectTo: 'profile' },
  {
    path: 'usage',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/jobs/pages/usage-layout/usage-layout').then((m) => m.UsageLayoutPage),
    children: [
      {
        path: '',
        loadComponent: () =>
          import('./features/jobs/pages/usage-overview/usage-overview').then(
            (m) => m.UsageOverviewPage,
          ),
      },
      {
        path: 'history',
        loadComponent: () =>
          import('./features/jobs/pages/usage-history/usage-history').then(
            (m) => m.UsageHistoryPage,
          ),
      },
    ],
  },
  // The usage pages used to live under /account; keep old links and bookmarks working.
  { path: 'account/usage/history', pathMatch: 'full', redirectTo: 'usage/history' },
  { path: 'account/usage', pathMatch: 'full', redirectTo: 'usage' },
  {
    path: 'account',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/auth/pages/account-security/account-security').then(
        (m) => m.AccountSecurityPage,
      ),
  },
  {
    path: 'account/link',
    loadComponent: () =>
      import('./features/auth/pages/account-link/account-link').then((m) => m.AccountLinkPage),
  },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [authGuard],
    loadComponent: () => import('./features/home/pages/home/home').then((m) => m.HomePage),
  },
  { path: 'scrape', pathMatch: 'full', redirectTo: 'scrape/vieclam24h' },
  {
    path: 'scrape/facebook',
    canActivate: [authGuard],
    data: { source: 'facebook' },
    loadComponent: () =>
      import('./features/jobs/pages/scrape-jobs/scrape-jobs').then((m) => m.ScrapeJobsPage),
  },
  {
    path: 'scrape/vieclam24h',
    canActivate: [authGuard],
    data: { source: 'vieclam24h' },
    loadComponent: () =>
      import('./features/jobs/pages/scrape-jobs/scrape-jobs').then((m) => m.ScrapeJobsPage),
  },
  {
    path: 'my-scraped-jobs',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/jobs/pages/my-scraped-jobs/my-scraped-jobs').then(
        (m) => m.MyScrapedJobsPage,
      ),
  },
  {
    path: 'history',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/jobs/pages/run-history/run-history').then((m) => m.RunHistoryPage),
  },
  {
    path: 'admin',
    canActivate: [adminGuard],
    loadComponent: () =>
      import('./features/admin/pages/dashboard/dashboard').then((m) => m.AdminDashboard),
    children: [
      {
        path: '',
        pathMatch: 'full',
        loadComponent: () =>
          import('./features/admin/pages/overview/overview').then((m) => m.AdminOverview),
      },
      {
        path: 'users',
        loadComponent: () =>
          import('./features/admin/components/membership/membership').then((m) => m.Membership),
      },
      {
        path: 'sources',
        loadComponent: () =>
          import('./features/admin/pages/sources/sources').then((m) => m.AdminSources),
      },
      {
        path: 'settings',
        loadComponent: () =>
          import('./features/admin/components/catalog-settings/catalog-settings').then(
            (m) => m.CatalogSettingsComponent,
          ),
      },
    ],
  },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/pages/login/login').then((m) => m.LoginComponent),
  },
  {
    path: 'register',
    data: { signup: true },
    loadComponent: () => import('./features/auth/pages/login/login').then((m) => m.LoginComponent),
  },
  {
    path: 'auth/callback',
    loadComponent: () => import('./features/auth/pages/login/login').then((m) => m.LoginComponent),
  },
  {
    path: 'jobs/:id',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/jobs/pages/job-detail/job-detail').then((m) => m.JobDetailPage),
  },
  { path: 'jobs', pathMatch: 'full', redirectTo: 'scrape' },
  {
    path: '**',
    loadComponent: () =>
      import('./features/errors/pages/not-found/not-found').then((m) => m.NotFoundPage),
  },
];
