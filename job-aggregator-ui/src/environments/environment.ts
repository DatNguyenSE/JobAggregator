// Public browser configuration. Never put credentials or client secrets here.
export const environment = {
  apiBaseUrl: 'http://localhost:5233/api/',

  cognito: {
    userPoolId: 'ap-southeast-1_X1dfux91l',
    userPoolClientId: '3vn2393bbgadsd25bog6ijbuqg',
    domain: 'jobagg-a8ed3480-a058-11f1-8efd-02d611e689a5.auth.ap-southeast-1.amazoncognito.com',
    redirectSignIn: 'http://localhost:4200/auth/callback',
    redirectSignOut: 'http://localhost:4200/',
  },
} as const;
