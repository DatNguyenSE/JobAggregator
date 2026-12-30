import { HttpErrorResponse } from '@angular/common/http';
import { TimeoutError } from 'rxjs';
export class AppError extends Error {
  constructor(
    message: string,
    readonly status = 0,
    readonly code?: string,
    readonly currentUser?: unknown,
    readonly fieldErrors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = 'AppError';
  }
}

/**
 * Error codes whose server message is written for the user and shown as is. Any other error gets the app's own
 * text for its status, so an internal detail in a response body can never reach the screen. Keep this list in
 * step with the codes the API returns (src/JobAggregator.Presentation/Http/ApiErrors.cs).
 */
const WHITELISTED_CODES = new Set([
  // Scraping: what is wrong with the request, or why it cannot run right now.
  'scrape_invalid',
  'scrape_conflict',
  'scrape_access_denied',
  // Sign-in and account linking
  'account_check_unavailable',
  'linked_account',
  'account_link_conflict',
  'google_link_required',
  'validation_error',
  'account_suspended',
  'self_account',
  'protected_admin',
  'user_not_found',
  'version_conflict',
  'operation_conflict',
  'status_sync_pending',
  'status_sync_failed',
  'status_sync_not_retryable',
  'protection_check_unavailable',
  // Apply by email
  'apply_not_ready',
  'apply_daily_limit',
  'apply_not_configured',
  'gmail_reconnect',
  'gmail_send_failed',
]);

export function normalizeHttpError(error: unknown): AppError {
  if (error instanceof AppError) return error;
  if (error instanceof TimeoutError)
    return new AppError('Máy chủ phản hồi quá lâu. Vui lòng thử lại.', 408);
  if (!(error instanceof HttpErrorResponse))
    return new AppError('Không thể hoàn tất yêu cầu. Vui lòng thử lại.');

  const fields: unknown = error.error?.errors;
  if (error.status === 400 && fields && typeof fields === 'object' && !Array.isArray(fields)) {
    const fieldErrors = Object.fromEntries(
      Object.entries(fields).filter(
        ([, messages]) =>
          Array.isArray(messages) && messages.every((message) => typeof message === 'string'),
      ),
    );
    return new AppError(
      'Thông tin gửi lên chưa hợp lệ. Vui lòng kiểm tra lại.',
      400,
      'validation_error',
      undefined,
      fieldErrors,
    );
  }

  if (
    error.error?.code &&
    WHITELISTED_CODES.has(error.error.code) &&
    typeof error.error.message === 'string' &&
    error.error.message.length <= 500
  ) {
    return new AppError(
      error.error.message,
      error.status,
      error.error.code,
      error.error.currentUser,
    );
  }

  const messages: Record<number, string> = {
    0: 'Không thể kết nối máy chủ. Vui lòng kiểm tra mạng.',
    400: 'Thông tin gửi lên chưa hợp lệ. Vui lòng kiểm tra lại.',
    401: 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.',
    403: 'Bạn không có quyền thực hiện thao tác này.',
    404: 'Không tìm thấy dữ liệu được yêu cầu.',
    409: 'Dữ liệu hoặc tác vụ đã thay đổi. Vui lòng tải lại.',
    429: 'Có quá nhiều yêu cầu. Vui lòng thử lại sau.',
  };
  return new AppError(
    messages[error.status] ?? 'Máy chủ đang gặp lỗi. Vui lòng thử lại sau.',
    error.status,
  );
}
