import { Injectable } from '@angular/core';
import * as cognito from 'aws-amplify/auth';
// SDK boundary: mock this service in tests; components never import the provider SDK.
@Injectable({ providedIn: 'root' })
export class CognitoClient {
  session = () => cognito.fetchAuthSession();
  signOut = () => cognito.signOut();
  signIn = (input: Parameters<typeof cognito.signIn>[0]) => cognito.signIn(input);
  signUp = (input: Parameters<typeof cognito.signUp>[0]) => cognito.signUp(input);
  confirmSignUp = (input: Parameters<typeof cognito.confirmSignUp>[0]) =>
    cognito.confirmSignUp(input);
  resendSignUpCode = (input: Parameters<typeof cognito.resendSignUpCode>[0]) =>
    cognito.resendSignUpCode(input);
  resetPassword = (input: Parameters<typeof cognito.resetPassword>[0]) =>
    cognito.resetPassword(input);
  confirmResetPassword = (input: Parameters<typeof cognito.confirmResetPassword>[0]) =>
    cognito.confirmResetPassword(input);
  confirmSignIn = (input: Parameters<typeof cognito.confirmSignIn>[0]) =>
    cognito.confirmSignIn(input);
  mfaPreference = () => cognito.fetchMFAPreference();
  setUpTOTP = () => cognito.setUpTOTP();
  verifyTOTP = (code: string) => cognito.verifyTOTPSetup({ code });
  preferTOTP = () => cognito.updateMFAPreference({ totp: 'PREFERRED' });
  google = () => cognito.signInWithRedirect({ provider: 'Google' });
}

export type SignInStep = Awaited<ReturnType<CognitoClient['signIn']>>['nextStep'];
