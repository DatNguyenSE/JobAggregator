import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './services/auth.service';
import { environment } from '../../../environments/environment';

export const adminGuard: CanActivateFn = async () => {
  // [DEV TOGGLE] Cho qua trực tiếp khi ở Dev Mode
  if (environment.devBypassAuth) return true;

  const auth = inject(AuthService),
    router = inject(Router);
  try {
    if (!(await auth.restoreForNavigation())) return router.createUrlTree(['/login']);
    return auth.isAdmin() || router.createUrlTree(['/']);
  } catch {
    return router.createUrlTree(['/login'], { queryParams: { session: 'check' } });
  }
};
