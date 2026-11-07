import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LoginComponent } from './login';
import { AuthService } from '../../../../core/auth/services/auth.service';
describe('Custom login form', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { restore: async () => false } },
      ],
    }).compileComponents();
  });
  it('renders native credentials and Google entry without making authentication calls', async () => {
    const f = TestBed.createComponent(LoginComponent);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    expect(f.nativeElement.querySelector('input[type=email]')).not.toBeNull();
    expect(f.nativeElement.querySelector('input[type=password]')).not.toBeNull();
    expect(f.nativeElement.querySelector('.google').textContent).toContain('Tiếp tục với Google');
    expect(f.nativeElement.querySelector('button[type=submit]').disabled).toBeTrue();
  });
  it('clears credentials when moving between recovery and login', () => {
    const f = TestBed.createComponent(LoginComponent);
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
