// Production build configuration, swapped in for environment.ts by angular.json (fileReplacements).
// Regenerated from CloudFormation outputs by scripts/deploy-frontend.ps1. Public values only; never put secrets here.
export const environment = {
  apiBaseUrl: '/api/', // same origin: CloudFront forwards /api/* to API Gateway
  cognito: {
    userPoolId: 'ap-southeast-1_X1dfux91l',
    userPoolClientId: '3vn2393bbgadsd25bog6ijbuqg',
    domain: 'jobagg-a8ed3480-a058-11f1-8efd-02d611e689a5.auth.ap-southeast-1.amazoncognito.com',
    redirectSignIn: 'https://REPLACE_DISTRIBUTION.cloudfront.net/auth/callback',
    redirectSignOut: 'https://REPLACE_DISTRIBUTION.cloudfront.net/',
  },
} as const;
