import { AppError, normalizeHttpError } from './app-error';

/** What kind of problem the user is looking at. Drives the icon, the colour and the advice shown. */
export type ErrorKind =
  | 'offline'
  | 'timeout'
  | 'session'
  | 'forbidden'
  | 'notFound'
  | 'conflict'
  | 'rateLimit'
  | 'validation'
  | 'server'
  | 'unknown';

/** A problem written for a person who does not know what an API is. */
export interface ErrorView {
  kind: ErrorKind;
  /** Short headline: what happened. */
  title: string;
  /** One or two sentences: why, in plain words. */
  message: string;
  /** Concrete things the user can do, in order. */
  hints: readonly string[];
  /** Trying the same thing again may work. */
  retryable: boolean;
  /** HTTP status or error code, for the "Mã lỗi" line a support person asks for. */
  reference?: string;
}

const COPY: Record<ErrorKind, Omit<ErrorView, 'kind' | 'reference'>> = {
  offline: {
    title: 'Không kết nối được máy chủ',
    message:
      'GomViec chưa nhận được phản hồi từ máy chủ. Có thể mạng đang gián đoạn hoặc hệ thống đang được bảo trì.',
    hints: [
      'Kiểm tra Wi‑Fi hoặc dữ liệu di động của bạn.',
      'Đợi khoảng một phút rồi bấm “Thử lại”.',
    ],
    retryable: true,
  },
  timeout: {
    title: 'Máy chủ phản hồi quá lâu',
    message: 'Yêu cầu của bạn mất nhiều thời gian hơn bình thường nên đã bị dừng.',
    hints: ['Bấm “Thử lại”. Lần thứ hai thường nhanh hơn.'],
    retryable: true,
  },
  session: {
    title: 'Phiên đăng nhập đã hết hạn',
    message: 'Để bảo vệ tài khoản, bạn cần đăng nhập lại sau một thời gian không hoạt động.',
    hints: ['Đăng nhập lại để tiếp tục. Dữ liệu của bạn vẫn được giữ nguyên.'],
    retryable: false,
  },
  forbidden: {
    title: 'Bạn không có quyền thực hiện thao tác này',
    message: 'Tài khoản hiện tại chưa được cấp quyền cho chức năng này.',
    hints: ['Liên hệ quản trị viên nếu bạn cần được cấp quyền.'],
    retryable: false,
  },
  notFound: {
    title: 'Không tìm thấy nội dung',
    message: 'Nội dung bạn tìm có thể đã bị xoá hoặc đường dẫn không còn đúng.',
    hints: ['Quay lại trang trước hoặc về trang chủ để tìm lại.'],
    retryable: false,
  },
  conflict: {
    title: 'Dữ liệu vừa được thay đổi',
    message: 'Có thay đổi mới trong lúc bạn đang thao tác, nên yêu cầu chưa được áp dụng.',
    hints: ['Tải lại để xem dữ liệu mới nhất rồi thực hiện lại.'],
    retryable: true,
  },
  rateLimit: {
    title: 'Bạn thao tác hơi nhanh',
    message: 'Hệ thống đang tạm giới hạn để đảm bảo ổn định cho mọi người.',
    hints: ['Đợi vài giây rồi thử lại.'],
    retryable: true,
  },
  validation: {
    title: 'Thông tin chưa hợp lệ',
    message: 'Một số thông tin bạn nhập chưa đúng định dạng.',
    hints: ['Xem lại các ô được đánh dấu đỏ rồi gửi lại.'],
    retryable: false,
  },
  server: {
    title: 'Hệ thống đang gặp sự cố',
    message: 'Đây là lỗi từ phía GomViec, không phải do bạn. Chúng tôi đã ghi nhận sự cố.',
    hints: [
      'Thử lại sau ít phút.',
      'Nếu lỗi kéo dài, hãy báo cho quản trị viên kèm mã lỗi bên dưới.',
    ],
    retryable: true,
  },
  unknown: {
    title: 'Chưa thể hoàn tất yêu cầu',
    message: 'Đã có lỗi không mong muốn xảy ra.',
    hints: ['Thử lại. Nếu vẫn lỗi, hãy tải lại trang.'],
    retryable: true,
  },
};

const SERVER_TITLE: Partial<Record<ErrorKind, string>> = {
  forbidden: 'Không đủ quyền thực hiện',
  rateLimit: 'Đã đạt giới hạn cho phép',
  conflict: 'Chưa thể thực hiện lúc này',
  validation: 'Thông tin chưa hợp lệ',
  notFound: 'Không tìm thấy dữ liệu',
  server: 'Hệ thống đang gặp sự cố',
};

/**
 * Codes whose situation is known well enough to explain fully. They replace both the generic copy and the
 * one-line server message, which says what failed but not what the user should do about it.
 */
const CODE_COPY: Partial<Record<string, Omit<ErrorView, 'reference'>>> = {
  account_check_unavailable: {
    kind: 'server',
    title: 'Chưa xác minh được tài khoản Google',
    message:
      'Trước khi đăng nhập bằng Google, GomViec kiểm tra xem email này đã có tài khoản chưa để không tạo trùng. Bước kiểm tra đó đang không phản hồi, nên bạn chưa được đăng nhập. Tài khoản và dữ liệu của bạn vẫn an toàn.',
    hints: [
      'Bấm “Thử lại” sau ít phút.',
      'Nếu bạn đã đăng ký bằng email và mật khẩu, hãy đăng nhập theo cách đó.',
      'Nếu vẫn không được, báo quản trị viên kèm mã lỗi bên dưới.',
    ],
    retryable: true,
  },
  google_link_required: {
    kind: 'conflict',
    title: 'Email này đã có tài khoản GomViec',
    message:
      'Bạn từng đăng ký bằng email và mật khẩu với chính email Google này. Để giữ nguyên dữ liệu, hãy vào tài khoản cũ rồi liên kết Google một lần, sau đó có thể đăng nhập bằng Google bình thường.',
    hints: [
      'Bấm “Đăng nhập bằng mật khẩu” bên dưới.',
      'Vào Tài khoản & bảo mật, chọn “Liên kết Google”.',
      'Lần sau chỉ cần bấm “Tiếp tục với Google”.',
    ],
    retryable: false,
  },
};

function kindOf(error: AppError): ErrorKind {
  if (error.status === 0 && error.message.includes('kết nối')) return 'offline';
  switch (error.status) {
    case 0:
      return 'unknown';
    case 408:
      return 'timeout';
    case 401:
      return 'session';
    case 403:
      return 'forbidden';
    case 404:
      return 'notFound';
    case 409:
      return 'conflict';
    case 429:
      return 'rateLimit';
    case 400:
    case 422:
      return 'validation';
    default:
      return error.status >= 500 ? 'server' : 'unknown';
  }
}

/**
 * Turns any thrown value into a headline, an explanation and next steps a non-technical user can follow.
 * A message the server wrote for the user (a whitelisted code) replaces the generic explanation.
 */
export function describeError(error: unknown): ErrorView {
  const appError = normalizeHttpError(error);
  const known = appError.code ? CODE_COPY[appError.code] : undefined;
  if (known) return { ...known, reference: appError.code };
  const kind = kindOf(appError);
  if (kind === 'offline' && typeof navigator !== 'undefined' && navigator.onLine === false) {
    return {
      kind,
      title: 'Thiết bị đang mất kết nối mạng',
      message: 'Trình duyệt báo rằng bạn đang ngoại tuyến, nên GomViec không thể tải dữ liệu.',
      hints: ['Bật Wi‑Fi hoặc dữ liệu di động.', 'Khi có mạng trở lại, bấm “Thử lại”.'],
      retryable: true,
    };
  }
  const copy = COPY[kind];
  // A whitelisted code carries a message the server wrote for this exact case; generic advice would contradict it.
  const fromServer = Boolean(appError.code) && appError.code !== 'validation_error';
  return {
    kind,
    title: fromServer ? (SERVER_TITLE[kind] ?? 'Chưa thể tiếp tục') : copy.title,
    message: fromServer ? appError.message : copy.message,
    hints: fromServer ? [] : copy.hints,
    retryable: copy.retryable,
    reference: appError.code ?? (appError.status ? `HTTP ${appError.status}` : undefined),
  };
}

/** Builds a view from a message that is already user-facing text (for example from authErrorMessage). */
export function describeMessage(message: string): ErrorView {
  const lower = message.toLowerCase();
  // These are the generic texts normalizeHttpError writes per status; the fuller copy explains them better.
  if (lower.includes('không thể kết nối')) return { kind: 'offline', ...COPY.offline };
  if (lower.includes('quá lâu')) return { kind: 'timeout', ...COPY.timeout };
  if (lower.includes('máy chủ đang gặp lỗi')) return { kind: 'server', ...COPY.server };
  if (lower.includes('quá nhiều yêu cầu')) return { kind: 'rateLimit', ...COPY.rateLimit };
  if (lower.includes('phiên đăng nhập đã hết hạn')) return { kind: 'session', ...COPY.session };
  if (lower.includes('không có quyền')) return { kind: 'forbidden', ...COPY.forbidden };
  if (lower.includes('không tìm thấy')) return { ...COPY.notFound, kind: 'notFound', message };
  if (lower.includes('đã thay đổi')) return { kind: 'conflict', ...COPY.conflict };
  return { ...COPY.unknown, kind: 'unknown', title: 'Chưa thể hoàn tất', message, hints: [] };
}
