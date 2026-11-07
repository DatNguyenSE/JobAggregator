import { REQUEST_TIMEOUT } from './request-context';
import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HttpClient, HttpContext, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { apiErrorInterceptor } from './api-error.interceptor';
import { SessionState } from '../auth/services/session-state.service';
import { AppError } from '../errors/app-error';
import { API_BASE_URL } from '../config/api.config';
describe('Central API errors', () => {
  let http: HttpClient,
    api: HttpTestingController,
    state: SessionState,
    router: Router,
    url: string;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([apiErrorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    api = TestBed.inject(HttpTestingController);
    state = TestBed.inject(SessionState);
    router = TestBed.inject(Router);
    spyOn(router, 'navigate').and.resolveTo(true);
    url = TestBed.inject(API_BASE_URL) + 'jobs/scrape';
    state.set({ id: 'u', role: 'Admin', status: 'Active' }, 'admin@example.com');
  });
  afterEach(() => api.verify());
  it('clears UI identity and redirects on 401, without replaying a POST', () => {
    let error: AppError | undefined;
    http.post(url, {}).subscribe({ error: (e) => (error = e) });
    api.expectOne(url).flush({}, { status: 401, statusText: 'Unauthorized' });
    expect(state.user()).toBeNull();
    expect(router.navigate).toHaveBeenCalledTimes(1);
    expect(error?.status).toBe(401);
    api.expectNone(url);
  });
  it('does not log out on 403 and hides internal server messages', () => {
    let error: AppError | undefined;
    http.post(url, {}).subscribe({ error: (e) => (error = e) });
    api
      .expectOne(url)
      .flush({ message: 'sensitive database details' }, { status: 403, statusText: 'Forbidden' });
    expect(state.user()).not.toBeNull();
    expect(router.navigate).not.toHaveBeenCalled();
    expect(error?.message).not.toContain('sensitive');
    expect(error?.status).toBe(403);
  });
  it('normalizes timeout without retrying a mutation', fakeAsync(() => {
    let error: AppError | undefined;
    http
      .post(url, {}, { context: new HttpContext().set(REQUEST_TIMEOUT, 10) })
      .subscribe({ error: (e) => (error = e) });
    const req = api.expectOne(url);
    tick(11);
    expect(req.cancelled).toBeTrue();
    expect(error?.status).toBe(408);
    api.expectNone(url);
  }));
  it('normalizes network and server failures', () => {
    for (const status of [0, 500]) {
      let error: AppError | undefined;
      http.get(url).subscribe({ error: (e) => (error = e) });
      const req = api.expectOne(url);
      if (status === 0) req.error(new ProgressEvent('error'));
      else req.flush('secret', { status, statusText: 'Server Error' });
      expect(error instanceof AppError).toBeTrue();
      expect(error?.message).not.toContain('secret');
    }
  });
});
