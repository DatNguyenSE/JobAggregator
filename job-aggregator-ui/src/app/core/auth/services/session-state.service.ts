import { Injectable, computed, signal } from '@angular/core';
import { AppUser } from '../app-user.model';
@Injectable({ providedIn: 'root' })
export class SessionState {
  private readonly currentUser = signal<AppUser | null>(null);
  private readonly currentEmail = signal('');
  readonly user = this.currentUser.asReadonly();
  readonly email = this.currentEmail.asReadonly();
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');
  // Prevent pending profile requests restoring a session after logout/401.
  revision = 0;
  set(user: AppUser, email: string): void {
    this.currentUser.set(user);
    this.currentEmail.set(email);
  }
  clear(): void {
    this.revision++;
    this.currentUser.set(null);
    this.currentEmail.set('');
  }
}
