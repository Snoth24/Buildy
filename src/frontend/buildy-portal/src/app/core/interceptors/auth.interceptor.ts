/**
 * Auth Interceptor - Attaches the JWT Bearer token. Credentials (cookies) are sent only to
 * /api/auth/*, where the HttpOnly refresh cookie lives; the rest of the API uses the Bearer header.
 */

import { HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { AuthService } from '../auth/auth.service';
import { isAuthCookieRequest } from '../auth/auth-cookie';
import { isPlatformApiRequest } from '../auth/platform-request';

export const authInterceptor: HttpInterceptorFn = (req: HttpRequest<unknown>, next: HttpHandlerFn) => {
  // Platform routes authenticate with the platform operator token (platformAuthInterceptor).
  if (isPlatformApiRequest(req.url)) return next(req);

  const authService = inject(AuthService);
  const token = authService.getAccessToken();
  const withCredentials = isAuthCookieRequest(req.url);

  const isPublicEndpoint =
    req.url.includes('/auth/login') ||
    req.url.includes('/auth/register') ||
    req.url.includes('/auth/refresh') ||
    req.url.includes('/auth/logout') ||
    req.url.includes('/auth/forgot-password') ||
    req.url.includes('/auth/reset-password') ||
    req.url.includes('/public/');

  if (token && !isPublicEndpoint) {
    return next(
      req.clone({
        withCredentials,
        setHeaders: { Authorization: `Bearer ${token}` }
      })
    );
  }

  return next(req.clone({ withCredentials }));
};
