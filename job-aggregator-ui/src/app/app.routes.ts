import { adminGuard } from './core/auth/admin.guard';
import { Routes } from '@angular/router';
import { authGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  {
    path: 'account/profile',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/auth/pages/user-profile/user-profile').then((m) => m.UserProfilePage),
  },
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
  {
    path: 'scrape',
    canActivate: [authGuard],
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
  { path: 'jobs', redirectTo: 'scrape' },
  {
    path: '**',
    loadComponent: () =>
      import('./features/errors/pages/not-found/not-found').then((m) => m.NotFoundPage),
  },
];
