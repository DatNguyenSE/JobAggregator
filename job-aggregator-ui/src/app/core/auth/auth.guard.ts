import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './services/auth.service';
import { environment } from '../../../environments/environment';

export const authGuard: CanActivateFn = async () => {
  // [DEV TOGGLE] Cho qua trực tiếp khi ở Dev Mode
  if (environment.devBypassAuth) return true;

  const auth = inject(AuthService),
    router = inject(Router);
  try {
    return (await auth.restoreForNavigation()) || router.createUrlTree(['/login']);
  } catch {
    return router.createUrlTree(['/login'], { queryParams: { session: 'check' } });
  }
};
