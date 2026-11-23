import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './services/auth.service';
import { environment } from '../../../environments/environment';

export const adminGuard: CanActivateFn = async () => {
  const auth = inject(AuthService),
    router = inject(Router);

  // [DEV TOGGLE] Cho qua trực tiếp khi ở Dev Mode và đảm bảo nạp profile từ backend
  if (environment.devBypassAuth) {
    if (typeof auth.user === 'function' && !auth.user()) {
      try {
        await auth.restore();
      } catch (e) {
        console.warn('Dev mode: could not restore profile from backend', e);
      }
    }
    return true;
  }

  try {
    if (!(await auth.restoreForNavigation())) return router.createUrlTree(['/login']);
    return auth.isAdmin() || router.createUrlTree(['/']);
  } catch {
    return router.createUrlTree(['/login'], { queryParams: { session: 'check' } });
  }
};
