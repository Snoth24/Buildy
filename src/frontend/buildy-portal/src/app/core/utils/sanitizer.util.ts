/**
 * Client-side XSS & Input Sanitization Helpers (Task 15)
 */

const SAFE_URL_PROTOCOLS = new Set(['http:', 'https:', 'mailto:', 'tel:']);

export function sanitizeSafeUrl(rawUrl: string | undefined | null, fallback = '#'): string {
  if (!rawUrl) {
    return fallback;
  }

  // Same policy as the API (SafeUrls): browsers drop control characters and whitespace, and treat
  // "//host" and backslashes as another origin.
  const trimmed = rawUrl.replace(/[\u0000-\u001F\u007F\s]+/g, '');
  if (!trimmed || trimmed.length > 2048 || trimmed.includes('\\')) {
    return fallback;
  }

  if (trimmed.startsWith('#') || (trimmed.startsWith('/') && !trimmed.startsWith('//'))) {
    return trimmed;
  }

  if (trimmed.startsWith('//')) {
    return fallback;
  }

  try {
    const parsed = new URL(trimmed, 'https://buildy.local');
    if (SAFE_URL_PROTOCOLS.has(parsed.protocol)) {
      return trimmed;
    }
  } catch {
    return fallback;
  }

  return fallback;
}

export function sanitizePlainText(value: unknown, maxLength = 2000): string {
  if (typeof value !== 'string') {
    return '';
  }

  return value
    .replace(/<script\b[^<]*(?:(?!<\/script>)<[^<]*)*<\/script>/gi, '')
    .replace(/<[^>]+>/g, '')
    .trim()
    .slice(0, maxLength);
}

export function buildWhatsAppLink(phoneNumber: string, message?: string): string {
  const digits = phoneNumber.replace(/[^\d]/g, '');
  if (!digits) {
    return '#';
  }
  const base = `https://wa.me/${digits}`;
  if (!message || !message.trim()) {
    return base;
  }
  return `${base}?text=${encodeURIComponent(message.trim())}`;
}

export const ALLOWED_MEDIA_MIME_TYPES = [
  'image/jpeg',
  'image/png',
  'image/webp',
  'image/gif'
] as const;

export const MAX_MEDIA_SIZE_BYTES = 5 * 1024 * 1024; // 5 MB

export function validateMediaFile(file: { type: string; size: number; name: string }): string | null {
  if (!ALLOWED_MEDIA_MIME_TYPES.includes(file.type as (typeof ALLOWED_MEDIA_MIME_TYPES)[number])) {
    return `Formato no permitido (${file.type || file.name}). Solo se permiten JPG, PNG, WebP o GIF.`;
  }
  if (file.size <= 0) {
    return 'El archivo está vacío.';
  }
  if (file.size > MAX_MEDIA_SIZE_BYTES) {
    return `El archivo supera el máximo permitido de ${Math.round(MAX_MEDIA_SIZE_BYTES / (1024 * 1024))} MB.`;
  }
  return null;
}

const HEX_COLOR = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;
const SPACING = /^(?:\d{1,3}(?:\.\d{1,2})?(?:px|rem|em|%)?)(?:\s+\d{1,3}(?:\.\d{1,2})?(?:px|rem|em|%)?){0,3}$/;

/** Hex colors only (same rule as the published renderer); anything else gets the fallback. */
export function sanitizeColor(value: unknown, fallback: string): string {
  return typeof value === 'string' && HEX_COLOR.test(value.trim()) ? value.trim() : fallback;
}

/** CSS lengths such as "3rem 2rem" (same rule as the published renderer). */
export function sanitizeSpacing(value: unknown, fallback: string): string {
  return typeof value === 'string' && SPACING.test(value.trim()) ? value.trim() : fallback;
}
