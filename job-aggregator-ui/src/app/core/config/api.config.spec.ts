import { isApplicationApi } from './api.config';

describe('isApplicationApi', () => {
  describe('with an absolute base (direct API Gateway URL)', () => {
    const base = 'https://api.example.com/Prod/api/';

    it('accepts URLs under the API path', () => {
      expect(isApplicationApi('https://api.example.com/Prod/api/jobs/search', base)).toBeTrue();
    });

    it('rejects other origins and other paths', () => {
      expect(isApplicationApi('https://other.example.com/Prod/api/jobs', base)).toBeFalse();
      expect(isApplicationApi('https://api.example.com/Prod/other/jobs', base)).toBeFalse();
    });

    it('rejects URLs carrying credentials', () => {
      expect(
        isApplicationApi('https://user:secret@api.example.com/Prod/api/jobs', base),
      ).toBeFalse();
    });
  });

  describe('with a relative base (CloudFront forwards /api/* to the API)', () => {
    const base = '/api/';

    it('accepts same-origin API paths, relative or absolute', () => {
      expect(isApplicationApi('/api/jobs/search', base)).toBeTrue();
      expect(isApplicationApi(`${window.location.origin}/api/me`, base)).toBeTrue();
    });

    it('rejects other paths on this origin', () => {
      expect(isApplicationApi('/assets/logo.svg', base)).toBeFalse();
      expect(isApplicationApi('/apix/jobs', base)).toBeFalse();
    });

    it('rejects the same path on another origin, so tokens are never sent there', () => {
      expect(isApplicationApi('https://evil.example.com/api/jobs', base)).toBeFalse();
    });
  });
});
