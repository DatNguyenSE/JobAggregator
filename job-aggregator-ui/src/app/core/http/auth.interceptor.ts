import { inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { from, switchMap, throwError, catchError } from 'rxjs';
import { CognitoClient } from '../auth/services/cognito-client.service';
import { API_BASE_URL, isApplicationApi } from '../config/api.config';
import { AppError } from '../errors/app-error';
import { environment } from '../../../environments/environment';

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!isApplicationApi(request.url, inject(API_BASE_URL))) return next(request);

  // [DEV TOGGLE] Khi ở chế độ Dev Bypass, gắn token giả lập dev-local-token
  if (environment.devBypassAuth) {
    return next(request.clone({ setHeaders: { Authorization: `Bearer dev-local-token` } }));
  }

  // SDK refreshes expired tokens; never send a protected request anonymously.
  return from(inject(CognitoClient).session()).pipe(
    catchError((error: unknown) => {
      if (
        error instanceof Error &&
        ['NotAuthorizedException', 'UserUnAuthenticatedException'].includes(error.name)
      ) {
        return throwError(
          () => new AppError('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.', 401),
        );
      }
      return throwError(() => error);
    }),
    switchMap((session) => {
      const token = session.tokens?.accessToken.toString();
      return token
        ? next(request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }))
        : throwError(
            () => new AppError('Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.', 401),
          );
    }),
  );
};
