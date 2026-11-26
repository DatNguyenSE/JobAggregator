import { cognitoUserPoolsTokenProvider } from 'aws-amplify/auth/cognito';
import { sessionStorage } from 'aws-amplify/utils';
import { environment } from '../../../environments/environment';
import { configureAuth } from './auth.config';

describe('Cognito token storage', () => {
  it('selects session storage after configuration and clears only legacy tokens for this client', () => {
    const prefix = `CognitoIdentityServiceProvider.${environment.cognito.userPoolClientId}.`;
    const legacyKeys = [
      `${prefix}LastAuthUser`,
      `${prefix}example.accessToken`,
      `${prefix}example.refreshToken`,
      `${prefix}example.signInDetails`,
    ];
    const retainedKeys = [
      `${prefix}oauthState`,
      'CognitoIdentityServiceProvider.other.LastAuthUser',
    ];
    const setStorage = spyOn(cognitoUserPoolsTokenProvider, 'setKeyValueStorage').and.callThrough();

    try {
      for (const key of [...legacyKeys, ...retainedKeys]) localStorage.setItem(key, 'test');
      configureAuth();
      expect(setStorage.calls.mostRecent().args[0]).toBe(sessionStorage);
      for (const key of legacyKeys) expect(localStorage.getItem(key)).toBeNull();
      for (const key of retainedKeys) expect(localStorage.getItem(key)).toBe('test');
    } finally {
      for (const key of [...legacyKeys, ...retainedKeys]) localStorage.removeItem(key);
    }
  });
});
