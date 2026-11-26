import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { LoginComponent } from './login';
import { AuthService } from '../../../../core/auth/services/auth.service';
import { AccountLinkService } from '../../../../core/auth/services/account-link.service';
describe('Custom login form', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideRouter([{ path: 'register', component: LoginComponent, data: { signup: true } }]),
        { provide: AuthService, useValue: { restore: async () => false } },
        { provide: AccountLinkService, useValue: { pending: () => null } },
      ],
    }).compileComponents();
  });
  it('renders native credentials and Google entry without making authentication calls', async () => {
    const f = TestBed.createComponent(LoginComponent);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(f.nativeElement.querySelector('input[type=email]')).not.toBeNull();
    expect(f.nativeElement.querySelector('input[type=password]')).not.toBeNull();
    expect(f.nativeElement.querySelector('.google').textContent).toContain('Tiếp tục với Google');
    expect(f.nativeElement.querySelector('button[type=submit]').disabled).toBeTrue();
  });
  it('opens the sign-up form from the registration URL', async () => {
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/register', LoginComponent);
    harness.detectChanges();
    expect(page.mode).toBe('signup');
    expect(harness.routeNativeElement?.textContent).toContain('Tạo tài khoản');
  });
  it('clears credentials when moving between recovery and login', async () => {
    const f = TestBed.createComponent(LoginComponent);
    f.detectChanges();
    await f.whenStable();
    f.componentInstance.password = 'private-value';
    f.componentInstance.code = '123456';
    f.componentInstance.change('forgot');
    f.detectChanges();
    expect(f.componentInstance.password).toBe('');
    expect(f.componentInstance.code).toBe('');
    expect(f.nativeElement.querySelector('input[type=password]')).toBeNull();
    expect(f.nativeElement.textContent).toContain('Gửi mã xác nhận');
  });
});
