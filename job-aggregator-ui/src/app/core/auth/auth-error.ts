import { AppError } from '../errors/app-error';
export function authErrorMessage(error: unknown): string {
  if (error instanceof AppError) return error.message;
  const name = error instanceof Error ? error.name : '';
  const rawMessage = error instanceof Error ? error.message : '';

  if (name === 'NotAuthorizedException') {
    if (rawMessage.toLowerCase().includes('disabled')) {
      return 'Tài khoản đã bị khóa. Vui lòng liên hệ quản trị viên.';
    }
    return 'Email hoặc mật khẩu chưa đúng.';
  }

  const messages: Record<string, string> = {
    UserNotFoundException: 'Email hoặc mật khẩu chưa đúng.',
    UsernameExistsException: 'Email này đã có tài khoản. Hãy đăng nhập hoặc đặt lại mật khẩu.',
    EnableSoftwareTokenMFAException: 'Mã ứng dụng xác thực chưa đúng. Hãy thử mã mới.',
    SoftwareTokenMFANotFoundException: 'Chưa thiết lập ứng dụng xác thực. Hãy bắt đầu thiết lập lại.',
    CodeMismatchException: 'Mã xác nhận chưa đúng.',
    ExpiredCodeException: 'Mã đã hết hạn. Hãy yêu cầu mã mới.',
    LimitExceededException: 'Bạn đã thử nhiều lần. Vui lòng thử lại sau.',
    TooManyRequestsException: 'Có quá nhiều yêu cầu. Vui lòng thử lại sau.',
    InvalidPasswordException:
      'Mật khẩu cần ít nhất 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.',
    UserAlreadyAuthenticatedException:
      'Bạn đã có phiên đăng nhập. Vui lòng tải lại trang.',
    NetworkError: 'Không thể kết nối dịch vụ đăng nhập. Vui lòng kiểm tra mạng.',
  };
  
  // Handle HttpErrorResponse from backend API
  if (name === 'HttpErrorResponse' && (error as any).error && typeof (error as any).error.message === 'string') {
    return (error as any).error.message;
  }
  
  return messages[name] ?? 'Không thể hoàn tất yêu cầu. Vui lòng thử lại.';
}
