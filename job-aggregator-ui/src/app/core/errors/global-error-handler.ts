import { ErrorHandler, Injectable, inject } from '@angular/core';
import { AppError } from './app-error';
import { AppNotice } from './app-notice.service';

/**
 * Last stop for an error that no screen handled. It is always written to the console for the developer.
 *
 * A failed API call arrives here as an AppError: the interceptor has already removed the request, the token and
 * the server response from it, and the screen that made the call shows its own message. Nothing more is shown
 * for it. Any other error is a fault of the app itself, for example a script that no longer exists after a
 * release, so the user is told in a banner at the top to reload the page.
 */
@Injectable()
export class GlobalErrorHandler implements ErrorHandler {
  private readonly notice = inject(AppNotice);

  handleError(error: unknown): void {
    console.error('Unhandled exception:', error);
    if (isAppFault(error)) this.notice.show();
  }
}

function isAppFault(error: unknown): boolean {
  // A rejected promise that nobody handled arrives wrapped by zone.js; the real error is in `rejection`.
  const cause =
    typeof error === 'object' && error !== null && 'rejection' in error ? error.rejection : error;
  if (cause instanceof AppError) return false;
  // The browser reports some warnings as an error event without an exception (a ResizeObserver loop, a script
  // from another origin). Angular wraps the event in an Error; reloading the page would not help the user.
  if (
    cause instanceof Error &&
    typeof ErrorEvent !== 'undefined' &&
    cause.cause instanceof ErrorEvent
  )
    return false;
  return true;
}
