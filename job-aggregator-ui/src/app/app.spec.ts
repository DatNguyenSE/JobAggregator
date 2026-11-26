import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { App } from './app';
import { AuthService } from './core/auth/services/auth.service';
describe('App authentication shell', () => {
  it('shows sign-in and registration for guests and removes the obsolete account switch key', async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), { provide: AuthService, useValue: { user: signal(null) } }],
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    localStorage.setItem('job-aggregator.dev-user', 'admin');
    fixture.detectChanges();
    expect(localStorage.getItem('job-aggregator.dev-user')).toBeNull();
    expect(fixture.nativeElement.querySelector('a[href="/login"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('a[href="/register"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.main-nav')).toBeNull();
    expect(fixture.nativeElement.querySelector('.logout-btn')).toBeNull();
    expect(fixture.nativeElement.querySelector('router-outlet')).not.toBeNull();
  });
});
