/**
 * Non-blocking hints shown under inspector fields. They anticipate what the server-side
 * sanitization would discard (unsafe links, invalid colors) and common content mistakes.
 */

import { SectionDto } from '../../../core/models';
import { sanitizeSafeUrl } from '../../../core/utils/sanitizer.util';
import { FieldDef } from '../schema/section-schema';
import { isHexColor, sanitizeImageUrl } from '../utils/section-sanitizer';

export function fieldWarning(field: FieldDef, value: string, section: SectionDto | null): string | null {
  const v = (value ?? '').trim();
  switch (field.kind) {
    case 'url':
      if (v && !sanitizeSafeUrl(v, '')) return 'Enlace no válido: usa https://, mailto:, tel:, /ruta o #seccion.';
      if (!v && hasCompanionText(field.key, section)) return 'El botón no tiene enlace.';
      return null;
    case 'image':
      if (!v) return 'Agrega una imagen.';
      return sanitizeImageUrl(v) ? null : 'La imagen debe ser una URL https:// o subida a la biblioteca.';
    case 'color':
      return v && !isHexColor(v) ? 'Color no válido.' : null;
    case 'phone': {
      const digits = v.replace(/\D/g, '');
      if (field.key === 'phoneNumber' && digits.length < 8) return 'Incluye el código de país, p. ej. 51999123456.';
      return null;
    }
    case 'email':
      return v && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v) ? 'Correo no válido.' : null;
    default:
      if (field.key === 'alt' && !v) return 'El texto alternativo mejora la accesibilidad y el SEO.';
      if (field.maxLength && v.length >= field.maxLength) return `Máximo ${field.maxLength} caracteres.`;
      return null;
  }
}

function hasCompanionText(urlKey: string, section: SectionDto | null): boolean {
  if (!section) return false;
  const textKey = urlKey.replace(/Href$/, 'Text');
  const text = section.props[textKey];
  return textKey !== urlKey && typeof text === 'string' && text.trim().length > 0;
}
