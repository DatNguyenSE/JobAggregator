import { HttpErrorResponse } from '@angular/common/http';
import { TimeoutError } from 'rxjs';
export class AppError extends Error {
  constructor(
    message: string,
    readonly status = 0,
    readonly code?: string,
    readonly currentUser?: any
  ) {
    super(message);
    this.name = 'AppError';
  }
}

const WHITELISTED_CODES = new Set([
  'scrape_access_denied',
  'account_link_conflict',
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
  'protection_check_unavailable'
]);

export function normalizeHttpError(error: unknown): AppError {
  if (error instanceof AppError) return error;
  if (error instanceof TimeoutError)
    return new AppError('Máy chủ phản hồi quá lâu. Vui lòng thử lại.', 408);
  if (!(error instanceof HttpErrorResponse))
    return new AppError('Không thể hoàn tất yêu cầu. Vui lòng thử lại.');
    
  if (
    error.error?.code &&
    WHITELISTED_CODES.has(error.error.code) &&
    typeof error.error.message === 'string' &&
    error.error.message.length <= 500
  ) {
    return new AppError(error.error.message, error.status, error.error.code, error.error.currentUser);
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
