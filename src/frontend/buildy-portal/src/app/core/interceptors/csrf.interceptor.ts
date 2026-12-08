/**
 * CSRF Interceptor (Tareas 8 & 15)
 * Reads XSRF-TOKEN cookie when present and forwards X-CSRF-TOKEN header on mutating requests.
 */

import { HttpHandlerFn, HttpInterceptorFn, HttpRequest } from '@angular/common/http';

const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

export const csrfInterceptor: HttpInterceptorFn = (req: HttpRequest<unknown>, next: HttpHandlerFn) => {
  if (!MUTATING_METHODS.has(req.method.toUpperCase()) || typeof document === 'undefined') {
    return next(req);
  }

  const csrfToken = readCookie('XSRF-TOKEN') ?? readCookie('CSRF-TOKEN');
  if (!csrfToken || req.headers.has('X-CSRF-TOKEN')) {
    return next(req);
  }

  return next(
    req.clone({
      setHeaders: {
        'X-CSRF-TOKEN': csrfToken
      }
    })
  );
};

function readCookie(name: string): string | null {
  const prefix = `${name}=`;
  const parts = document.cookie ? document.cookie.split(';') : [];
  for (const part of parts) {
    const trimmed = part.trim();
    if (trimmed.startsWith(prefix)) {
      return decodeURIComponent(trimmed.slice(prefix.length));
    }
  }
  return null;
}
