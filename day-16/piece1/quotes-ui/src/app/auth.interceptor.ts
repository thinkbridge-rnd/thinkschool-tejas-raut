import { HttpInterceptorFn } from '@angular/common/http';

// Set at runtime, never in source code. sessionStorage is cleared when the tab closes.
export const ACCESS_TOKEN_KEY = 'access_token';

// Adds the bearer token to our own API requests only, so it is never sent to another host.
// An Authorization header already set on the request takes priority over the stored token.
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const token = sessionStorage.getItem(ACCESS_TOKEN_KEY)?.trim();

  if (!token || !req.url.startsWith('/api/') || req.headers.has('Authorization')) {
    return next(req);
  }

  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};
