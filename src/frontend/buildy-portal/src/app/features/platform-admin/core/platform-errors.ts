/**
 * Messages for failed platform calls. 401/403 never echo server details; known error codes
 * (ProblemDetails.title) are translated; anything else is generic.
 */

import { HttpErrorResponse } from '@angular/common/http';

const MESSAGES: Record<string, string> = {
  // SA-03 tenants
  'platform.reason_required': 'Indica un motivo de 5 a 500 caracteres.',
  'platform.operator_required': 'Tu sesión de plataforma no identifica al operador. Vuelve a iniciar sesión.',
  'platform.invalid_filter': 'Un filtro no es válido.',
  'platform.invalid_search': 'La búsqueda admite hasta 200 caracteres.',
  'platform.tenant_not_found': 'El tenant no existe.',
  'platform.tenant_already_suspended': 'El tenant ya estaba suspendido. Se recargó su estado.',
  'platform.tenant_already_active': 'El tenant ya estaba activo. Se recargó su estado.',
  // SA-04 users and memberships
  'platform.user_not_found': 'El usuario no existe.',
  'platform.membership_not_found': 'La membresía no existe o no pertenece a este usuario.',
  'platform.user_already_locked': 'La cuenta ya estaba bloqueada. Se recargó su estado.',
  'platform.user_not_locked': 'La cuenta no estaba bloqueada. Se recargó su estado.',
  'platform.cannot_target_self': 'No puedes aplicar esta acción a tu propia cuenta.',
  'platform.user_locked': 'La cuenta está bloqueada: desbloquéala antes de enviar el correo de acceso.',
  'platform.membership_already_active': 'La membresía ya estaba activa. Se recargó su estado.',
  'platform.membership_already_inactive': 'La membresía ya estaba inactiva. Se recargó su estado.',
  'platform.last_owner': 'No se puede desactivar: el tenant se quedaría sin un Owner activo.',
  'platform.email_delivery_unavailable': 'El correo no se pudo enviar: el servicio de correo no está disponible.'
};

export function platformErrorCode(error: unknown): string | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const title = (error.error as { title?: unknown } | null)?.title;
  return typeof title === 'string' ? title : null;
}

export function platformError(error: unknown, extra: Record<string, string> = {}): string {
  if (!(error instanceof HttpErrorResponse)) return 'No se pudo completar la operación.';
  if (error.status === 401) return 'Tu sesión de plataforma expiró. Vuelve a iniciar sesión.';
  if (error.status === 403) return 'No tienes un permiso de plataforma para esta acción.';
  if (error.status === 0) return 'No se pudo conectar con el API.';
  const code = platformErrorCode(error);
  if (code && (extra[code] ?? MESSAGES[code])) return extra[code] ?? MESSAGES[code];
  if (error.status === 503) return 'El servicio no está disponible. Inténtalo más tarde.';
  if (error.status === 404) return 'No se encontró el recurso.';
  return 'No se pudo completar la operación.';
}

/** A 409: the state changed meanwhile or a rule prevents it; the page reloads the detail. */
export function isConflict(error: unknown): boolean {
  return error instanceof HttpErrorResponse && error.status === 409;
}

export function pageCount(page: { pageSize: number }, total: number): number {
  return Math.max(1, Math.ceil(total / Math.max(1, page.pageSize)));
}
