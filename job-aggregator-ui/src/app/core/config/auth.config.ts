import { Amplify } from 'aws-amplify';
import { sessionStorage } from 'aws-amplify/utils';
import { cognitoUserPoolsTokenProvider } from 'aws-amplify/auth/cognito';
import 'aws-amplify/auth/enable-oauth-listener';
import { environment } from '../../../environments/environment';
export function configureAuth(): void {
  const config = environment.cognito;
  Amplify.configure({
    Auth: {
      Cognito: {
        userPoolId: config.userPoolId,
        userPoolClientId: config.userPoolClientId,
        loginWith: {
          email: true,
          oauth: {
            domain: config.domain,
            scopes: ['openid', 'email', 'profile'],
            redirectSignIn: [config.redirectSignIn],
            redirectSignOut: [config.redirectSignOut],
            responseType: 'code',
          },
        },
      },
    },
  });
  // Amplify.configure installs its default token storage, so override it afterwards.
  cognitoUserPoolsTokenProvider.setKeyValueStorage(sessionStorage);
  clearLegacyLocalTokens(config.userPoolClientId);
}

function clearLegacyLocalTokens(clientId: string): void {
  const prefix = `CognitoIdentityServiceProvider.${clientId}.`;
  const oauthKeys = new Set(['inflightOAuth', 'oauthSignIn', 'oauthPKCE', 'oauthState']);

  try {
    for (let index = localStorage.length - 1; index >= 0; index--) {
      const key = localStorage.key(index);
      if (key?.startsWith(prefix) && !oauthKeys.has(key.slice(prefix.length))) {
        localStorage.removeItem(key);
      }
    }
  } catch {
    // Storage may be unavailable in a restricted browser session.
  }
}
