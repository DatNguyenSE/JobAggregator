import { inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { Router } from '@angular/router';
import { catchError, throwError, timeout } from 'rxjs';
import { SessionState } from '../auth/services/session-state.service';
import { API_BASE_URL, isApplicationApi } from '../config/api.config';
import { normalizeHttpError } from '../errors/app-error';
import { REQUEST_TIMEOUT } from './request-context';
export const apiErrorInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isApplicationApi(request.url, inject(API_BASE_URL))) return next(request);
  const state = inject(SessionState),
    router = inject(Router);
  return next(request).pipe(
    timeout(request.context.get(REQUEST_TIMEOUT)),
    catchError((error) => {
      const normalized = normalizeHttpError(error);
      if (normalized.code === 'account_suspended') {
        state.clear();
        if (!router.url.startsWith('/login') && !router.url.startsWith('/auth/callback')) {
          void router.navigate(['/login'], { queryParams: { session: 'suspended' } });
        }
      } else if (normalized.status === 401) {
        state.clear();
        if (!router.url.startsWith('/login') && !router.url.startsWith('/auth/callback')) {
          void router.navigate(['/login'], { queryParams: { session: 'expired' } });
        }
      }
      // 403 is permission denial, not token expiration. Never retry mutations here.
      return throwError(() => normalized);
    }),
  );
};
