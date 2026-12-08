/**
 * Platform routes (/api/platform/*, /api/platform-admin/*) authenticate with the platform
 * operator token only:
 * - the tenant token is never sent to them (authInterceptor skips them) and the platform token
 *   is never sent anywhere else;
 * - a 401 ends the platform session and returns to the platform login; it never triggers the
 *   tenant refresh/logout of errorInterceptor.
 * Pages show their own messages for 403/404/409, so the generic toast is skipped.
 */

import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { isPlatformApiRequest } from '../../../core/auth/platform-request';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../../../core/interceptors/error.interceptor';
import { PlatformSessionService } from './platform-session.service';

const PLATFORM_LOGIN = /(^|\/)api\/platform\/auth\/login(\/|$)/i;

export const platformAuthInterceptor: HttpInterceptorFn = (req, next) => {
  if (!isPlatformApiRequest(req.url) || PLATFORM_LOGIN.test(req.url.split(/[?#]/)[0])) return next(req);

  const session = inject(PlatformSessionService);
  const router = inject(Router);
  const token = session.token();
  const request = req.clone({
    withCredentials: false,
    context: req.context.set(SKIP_AUTH_REFRESH_REDIRECT, true),
    setHeaders: token ? { Authorization: `Bearer ${token}` } : {}
  });

  return next(request).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && session.isAuthenticated()) {
        session.end('rejected', router.url);
      }
      return throwError(() => error);
    })
  );
};
