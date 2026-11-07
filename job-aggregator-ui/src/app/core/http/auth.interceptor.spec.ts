import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { authInterceptor } from './auth.interceptor';
import { CognitoClient } from '../auth/services/cognito-client.service';
import { environment } from '../../../environments/environment';
const API_BASE = environment.apiBaseUrl;
describe('Access token boundary', () => {
  let http: HttpClient, controller: HttpTestingController;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        {
          provide: CognitoClient,
          useValue: {
            session: async () => ({
              tokens: { accessToken: { toString: () => 'test-access-token' } },
            }),
          },
        },
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
  });
  afterEach(() => controller.verify());
  it('adds the access token to our API', async () => {
    http.get(API_BASE + 'jobs/facebook-groups').subscribe();
    await Promise.resolve();
    const req = controller.expectOne(API_BASE + 'jobs/facebook-groups');
    expect(req.request.headers.get('Authorization')).toBe('Bearer test-access-token');
    req.flush({});
  });
  it('does not leak tokens to an unrelated origin or path', () => {
    for (const url of [
      'https://example.com/api/jobs',
      new URL('/other', API_BASE).href,
      API_BASE.replace('/api/', '/api-evil/'),
    ]) {
      http.get(url).subscribe();
      const req = controller.expectOne(url);
      expect(req.request.headers.has('Authorization')).toBeFalse();
      req.flush({});
    }
  });
});
