import { InjectionToken } from '@angular/core';
import { environment } from '../../../environments/environment';
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => environment.apiBaseUrl,
});
export function isApplicationApi(url: string, base: string): boolean {
  const api = new URL(base, window.location.origin); // base may be relative (/api/) behind CloudFront
  const target = new URL(url, window.location.origin);
  return (
    target.origin === api.origin &&
    target.pathname.startsWith(api.pathname) &&
    !target.username &&
    !target.password
  );
}
