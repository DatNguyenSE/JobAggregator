import { HttpErrorResponse } from '@angular/common/http';
import { describeError } from './error-view';

function apiError(status: number, code: string, message: string): HttpErrorResponse {
  return new HttpErrorResponse({ status, error: { code, message } });
}

describe('describeError', () => {
  it('explains a Google sign-in whose account check could not run, without calling it a system fault', () => {
    const view = describeError(
      apiError(
        503,
        'account_check_unavailable',
        'Chưa thể kiểm tra tài khoản Google. Vui lòng thử lại.',
      ),
    );
    expect(view.title).toBe('Chưa xác minh được tài khoản Google');
    expect(view.title).not.toContain('sự cố');
    expect(view.retryable).toBeTrue();
    expect(view.hints.length).toBeGreaterThan(0);
    expect(view.reference).toBe('account_check_unavailable');
  });

  it('walks the user through linking when the Google email already has a password account', () => {
    const view = describeError(apiError(409, 'google_link_required', 'Email này đã có tài khoản.'));
    expect(view.title).toBe('Email này đã có tài khoản GomViec');
    expect(view.retryable).toBeFalse();
    expect(view.hints.join(' ')).toContain('Liên kết Google');
  });

  it('describes a network failure as a connection problem', () => {
    const view = describeError(new HttpErrorResponse({ status: 0 }));
    expect(view.kind).toBe('offline');
    expect(view.retryable).toBeTrue();
  });
});
