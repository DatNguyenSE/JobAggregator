import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './services/auth.service';

export const adminGuard: CanActivateFn = async () => {
  const auth = inject(AuthService),
    router = inject(Router);

  try {
    if (!(await auth.restoreForNavigation())) return router.createUrlTree(['/login']);
    return auth.isAdmin() || router.createUrlTree(['/']);
  } catch {
    return router.createUrlTree(['/login'], { queryParams: { session: 'check' } });
  }
};
