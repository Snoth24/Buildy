/**
 * Error Interceptor - RFC 7807 ProblemDetails + single-flight HttpOnly cookie refresh on 401
 */

import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { MessageService } from 'primeng/api';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from '../auth/auth.service';
import { ProblemDetails } from '../models';

export const SKIP_AUTH_REFRESH_REDIRECT = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const messageService = inject(MessageService);
  const router = inject(Router);
  const authService = inject(AuthService);

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      const skipRefresh =
        req.context.get(SKIP_AUTH_REFRESH_REDIRECT) ||
        req.url.includes('/auth/refresh') ||
        req.url.includes('/auth/login') ||
        req.url.includes('/auth/register') ||
        req.url.includes('/auth/logout');

      if (error.status === 401 && !skipRefresh) {
        return authService.refreshToken().pipe(
          switchMap(tokens => {
            const retried = req.clone({
              setHeaders: { Authorization: `Bearer ${tokens.accessToken}` }
            });
            return next(retried);
          }),
          catchError(refreshErr => {
            authService.logout();
            router.navigate(['/auth/login']);
            return throwError(() => refreshErr);
          })
        );
      }

      if (req.context.get(SKIP_AUTH_REFRESH_REDIRECT)) {
        return throwError(() => error);
      }

      const problem = error.error as Partial<ProblemDetails> | undefined;
      // The login page shows its own message for a suspended tenant (SA-03).
      if (error.status === 403 && problem?.title === 'identity.tenant_suspended') {
        return throwError(() => error);
      }
      const summary = problem?.title || 'Error en la solicitud';
      const detail = problem?.detail || extractValidationErrors(problem) || error.message;

      if (error.status === 403) {
        messageService.add({ severity: 'error', summary, detail: detail || 'No tienes permisos para esta acción.', life: 5000 });
      } else if (error.status === 404) {
        messageService.add({ severity: 'warn', summary, detail: detail || 'Recurso no encontrado.', life: 4000 });
      } else if (error.status === 409 || error.status === 422 || error.status === 400) {
        messageService.add({ severity: 'error', summary, detail: detail || 'Revisa los datos ingresados.', life: 5000 });
      } else if (error.status === 429) {
        messageService.add({ severity: 'warn', summary: 'Demasiadas solicitudes', detail: 'Espera un momento e intenta nuevamente.', life: 5000 });
      } else if (error.status >= 500) {
        messageService.add({ severity: 'error', summary: 'Error del servidor', detail: detail || 'Ocurrió un error inesperado.', life: 5000 });
      } else if (error.status === 0) {
        messageService.add({ severity: 'error', summary: 'Sin conexión', detail: 'No se pudo conectar con la API.', life: 5000 });
      }

      return throwError(() => error);
    })
  );
};

function extractValidationErrors(problem?: Partial<ProblemDetails>): string | undefined {
  if (!problem?.errors) {
    return undefined;
  }
  const messages = Object.values(problem.errors).flat().filter(Boolean);
  return messages.length > 0 ? messages.join(' ') : undefined;
}
