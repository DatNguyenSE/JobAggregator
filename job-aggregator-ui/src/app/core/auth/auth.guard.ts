import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './services/auth.service';
import { AppError } from '../errors/app-error';

export const authGuard: CanActivateFn = async () => {
  const auth = inject(AuthService),
    router = inject(Router);

  try {
    return (await auth.restoreForNavigation()) || router.createUrlTree(['/login']);
  } catch (error) {
    if (error instanceof AppError && error.code === 'google_link_required') {
      return router.createUrlTree(['/login'], { queryParams: { session: 'google-link' } });
    }
    return router.createUrlTree(['/login'], { queryParams: { session: 'check' } });
  }
};
