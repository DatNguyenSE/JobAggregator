import { ErrorHandler, Injectable, inject } from '@angular/core';
import { AppNotice } from './app-notice.service';
@Injectable()
export class GlobalErrorHandler implements ErrorHandler {
  private readonly notice = inject(AppNotice);
  handleError(_error: unknown): void {
    // No raw request, token, password or server response in console/telemetry.
    console.error('Unhandled exception:', _error);
    // this.notice.show(); // Ẩn thông báo theo yêu cầu của user để tránh chớp nhoáng trên UI
  }
}
