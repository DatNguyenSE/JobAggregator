import { TestBed } from '@angular/core/testing';
import {
  UrlTree,
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  provideRouter,
} from '@angular/router';
import { AuthService } from './services/auth.service';
import { adminGuard } from './admin.guard';
describe('Admin dashboard boundary', () => {
  const auth = { restoreForNavigation: async () => true, isAdmin: () => false };
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }],
    }),
  );
  const check = () =>
    TestBed.runInInjectionContext(() =>
      adminGuard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot),
    );
  it('rejects ordinary users regardless of paid membership', async () => {
    spyOn(auth, 'isAdmin').and.returnValue(false);
    const result = await check();
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/');
  });
  it('allows only authenticated admins', async () => {
    spyOn(auth, 'isAdmin').and.returnValue(true);
    expect(await check()).toBeTrue();
  });
  it('redirects signed-out users to login', async () => {
    spyOn(auth, 'restoreForNavigation').and.resolveTo(false);
    expect(TestBed.inject(Router).serializeUrl((await check()) as UrlTree)).toBe('/login');
  });
});
