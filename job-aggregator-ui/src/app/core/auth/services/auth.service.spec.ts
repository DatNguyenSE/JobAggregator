import { TestBed, fakeAsync, flushMicrotasks } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthService } from './auth.service';
import { CognitoClient } from './cognito-client.service';
import { API_BASE_URL } from '../../config/api.config';
describe('Session profile lifecycle', () => {
  let auth: AuthService, api: HttpTestingController, url: string;
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: CognitoClient,
          useValue: {
            session: async () => ({
              tokens: { idToken: { payload: { email: 'test@example.com' } } },
            }),
            signOut: async () => {},
          },
        },
      ],
    });
    auth = TestBed.inject(AuthService);
    api = TestBed.inject(HttpTestingController);
    url = TestBed.inject(API_BASE_URL) + 'me';
  });
  afterEach(() => api.verify());
  it('deduplicates concurrent profile checks', fakeAsync(() => {
    const a = auth.restore(),
      b = auth.restore();
    expect(a).toBe(b);
    let result = false;
    void a.then((value) => (result = value));
    flushMicrotasks();
    api.expectOne(url).flush({ id: 'u', role: 'User', status: 'Active' });
    flushMicrotasks();
    expect(result).toBeTrue();
    expect(auth.isAdmin()).toBeFalse();
    expect(auth.email()).toBe('test@example.com');
  }));
  it('does not resurrect a profile after logout', fakeAsync(() => {
    let result = true;
    void auth.restore().then((value) => (result = value));
    flushMicrotasks();
    const req = api.expectOne(url);
    void auth.logout();
    flushMicrotasks();
    req.flush({ id: 'u', role: 'Admin', status: 'Active' });
    flushMicrotasks();
    expect(result).toBeFalse();
    expect(auth.user()).toBeNull();
  }));
  it('does not accept suspended profile data', fakeAsync(() => {
    let rejected = false;
    void auth.restore().catch(() => (rejected = true));
    flushMicrotasks();
    api.expectOne(url).flush({ id: 'u', role: 'Admin', status: 'Suspended' });
    flushMicrotasks();
    expect(rejected).toBeTrue();
    expect(auth.user()).toBeNull();
  }));
});
