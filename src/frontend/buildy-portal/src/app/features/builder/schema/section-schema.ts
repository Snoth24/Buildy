/**
 * Section editing schema for the visual builder (Tarea 9).
 *
 * Describes, for each canonical SectionType (alcance.txt §3.10), which props the
 * inspector can edit and the default content of a freshly added section. The prop
 * keys match the format produced by the templates (Tarea 8) and consumed by
 * shared/section-renderer, so the preview always reflects what gets saved.
 */

import { CANONICAL_SECTION_TYPES, SectionStylesDto, SectionType } from '../../../core/models';
import { emptyCanvas } from '../canvas-editor/canvas-model';

export type FieldKind = 'text' | 'textarea' | 'url' | 'image' | 'color' | 'phone' | 'email';

export interface FieldDef {
  key: string;
  label: string;
  kind: FieldKind;
  placeholder?: string;
  maxLength?: number;
}

export interface ListDef {
  key: string;
  label: string;
  itemLabel: string;
  fields: FieldDef[];
  newItem: () => Record<string, string>;
  maxItems: number;
}

export interface SectionSchema {
  type: SectionType;
  label: string;
  icon: string;
  fields: FieldDef[];
  lists: ListDef[];
  defaults: () => Record<string, unknown>;
  defaultStyles: () => SectionStylesDto;
}

export const TEXT_MAX = 200;
export const TEXTAREA_MAX = 2000;
export const URL_MAX = 2048;

export const PADDING_PRESETS = [
  { label: 'Compacto', value: '2rem 1.5rem' },
  { label: 'Normal', value: '3rem 2rem' },
  { label: 'Amplio', value: '5rem 2rem' }
] as const;

const text = (key: string, label: string, placeholder?: string): FieldDef => ({ key, label, kind: 'text', placeholder, maxLength: TEXT_MAX });
const area = (key: string, label: string, placeholder?: string): FieldDef => ({ key, label, kind: 'textarea', placeholder, maxLength: TEXTAREA_MAX });
const url = (key: string, label: string, placeholder = 'https://… o #seccion'): FieldDef => ({ key, label, kind: 'url', placeholder, maxLength: URL_MAX });
const image = (key: string, label: string): FieldDef => ({ key, label, kind: 'image', maxLength: URL_MAX });
const color = (key: string, label: string): FieldDef => ({ key, label, kind: 'color' });

const lightStyles = (padding = '3rem 2rem'): SectionStylesDto => ({ padding, backgroundColor: '#ffffff' });

const SCHEMAS: Record<SectionType, SectionSchema> = {
  hero: {
    type: 'hero',
    label: 'Portada (Hero)',
    icon: 'pi pi-star',
    fields: [
      text('badge', 'Etiqueta superior'),
      text('headline', 'Titular principal'),
      area('subheadline', 'Subtítulo'),
      text('ctaText', 'Texto del botón principal'),
      url('ctaHref', 'Enlace del botón principal'),
      text('secondaryCtaText', 'Texto del botón secundario'),
      url('secondaryCtaHref', 'Enlace del botón secundario'),
      color('accentColor', 'Color de botones')
    ],
    lists: [],
    defaults: () => ({
      badge: 'Nuevo',
      headline: 'Título impactante para tu negocio',
      subheadline: 'Describe tu propuesta de valor en una línea clara.',
      ctaText: 'Contáctanos',
      ctaHref: '#contacto',
      accentColor: '#4f46e5'
    }),
    defaultStyles: () => ({ padding: '5rem 2rem', backgroundColor: '#f8fafc' })
  },
  about: {
    type: 'about',
    label: 'Nosotros',
    icon: 'pi pi-users',
    fields: [text('title', 'Título'), area('body', 'Texto'), text('highlight', 'Frase destacada')],
    lists: [],
    defaults: () => ({
      title: 'Sobre nosotros',
      body: 'Comparte la historia y el propósito de tu negocio.',
      highlight: 'Atención garantizada'
    }),
    defaultStyles: () => lightStyles()
  },
  services: {
    type: 'services',
    label: 'Servicios',
    icon: 'pi pi-briefcase',
    fields: [text('title', 'Título'), area('subtitle', 'Subtítulo')],
    lists: [
      {
        key: 'items',
        label: 'Servicios',
        itemLabel: 'Servicio',
        fields: [text('title', 'Nombre'), area('description', 'Descripción')],
        newItem: () => ({ title: 'Nuevo servicio', description: 'Descripción breve' }),
        maxItems: 12
      }
    ],
    defaults: () => ({
      title: 'Nuestros servicios',
      subtitle: 'Lo que ofrecemos para ti',
      items: [
        { title: 'Servicio 1', description: 'Descripción breve' },
        { title: 'Servicio 2', description: 'Descripción breve' }
      ]
    }),
    defaultStyles: () => lightStyles()
  },
  gallery: {
    type: 'gallery',
    label: 'Galería',
    icon: 'pi pi-images',
    fields: [text('title', 'Título')],
    lists: [
      {
        key: 'items',
        label: 'Imágenes',
        itemLabel: 'Imagen',
        fields: [image('imageUrl', 'Imagen'), text('caption', 'Leyenda / texto alternativo')],
        newItem: () => ({ imageUrl: 'https://placehold.co/600x400/4F46E5/FFFFFF?text=Foto', caption: 'Nueva foto' }),
        maxItems: 24
      }
    ],
    defaults: () => ({
      title: 'Galería',
      items: [{ imageUrl: 'https://placehold.co/600x400/4F46E5/FFFFFF?text=Trabajo+1', caption: 'Proyecto 1' }]
    }),
    defaultStyles: () => lightStyles()
  },
  testimonials: {
    type: 'testimonials',
    label: 'Testimonios',
    icon: 'pi pi-comment',
    fields: [text('title', 'Título')],
    lists: [
      {
        key: 'items',
        label: 'Testimonios',
        itemLabel: 'Testimonio',
        fields: [area('quote', 'Cita'), text('author', 'Autor'), text('role', 'Cargo o detalle')],
        newItem: () => ({ quote: 'Excelente atención.', author: 'Cliente', role: '' }),
        maxItems: 12
      }
    ],
    defaults: () => ({
      title: 'Lo que opinan nuestros clientes',
      items: [{ quote: 'Excelente atención y resultados.', author: 'Cliente feliz' }]
    }),
    defaultStyles: () => lightStyles()
  },
  contact: {
    type: 'contact',
    label: 'Contacto',
    icon: 'pi pi-map-marker',
    fields: [
      text('title', 'Título'),
      text('address', 'Dirección'),
      { key: 'phone', label: 'Teléfono', kind: 'phone', maxLength: 40 },
      { key: 'email', label: 'Correo', kind: 'email', maxLength: 254 },
      text('hours', 'Horario')
    ],
    lists: [],
    defaults: () => ({
      title: 'Encuéntranos',
      address: 'Av. Principal 123',
      phone: '+51 999 000 000',
      hours: 'Lun - Sáb 9:00 - 19:00'
    }),
    defaultStyles: () => lightStyles()
  },
  form: {
    type: 'form',
    label: 'Formulario',
    icon: 'pi pi-inbox',
    fields: [text('title', 'Título'), area('subtitle', 'Subtítulo'), text('submitText', 'Texto del botón')],
    lists: [],
    defaults: () => ({
      title: 'Solicita información',
      subtitle: 'Te responderemos en breve',
      submitText: 'Enviar solicitud'
    }),
    defaultStyles: () => ({ padding: '3rem 2rem', backgroundColor: '#f8fafc' })
  },
  cta: {
    type: 'cta',
    label: 'Llamado a la acción',
    icon: 'pi pi-megaphone',
    fields: [
      text('title', 'Título'),
      area('body', 'Texto'),
      text('buttonText', 'Texto del botón'),
      url('buttonHref', 'Enlace del botón'),
      color('accentColor', 'Color del botón')
    ],
    lists: [],
    defaults: () => ({
      title: '¿Empezamos hoy?',
      body: 'Agenda una reunión o pide tu presupuesto sin costo.',
      buttonText: 'Contactar',
      buttonHref: '#contacto',
      accentColor: '#4f46e5'
    }),
    defaultStyles: () => ({ padding: '4rem 2rem', backgroundColor: '#eef2ff' })
  },
  whatsapp: {
    type: 'whatsapp',
    label: 'WhatsApp',
    icon: 'pi pi-whatsapp',
    fields: [
      text('title', 'Título'),
      area('body', 'Texto'),
      text('buttonText', 'Texto del botón'),
      { key: 'phoneNumber', label: 'Número de WhatsApp (con código de país)', kind: 'phone', placeholder: '51999123456', maxLength: 20 },
      area('message', 'Mensaje prellenado')
    ],
    lists: [],
    defaults: () => ({
      title: 'Escríbenos por WhatsApp',
      body: 'Atención directa e inmediata.',
      phoneNumber: '51999123456',
      message: 'Hola, quiero más información',
      buttonText: 'Chatear por WhatsApp'
    }),
    defaultStyles: () => lightStyles()
  },
  text: {
    type: 'text',
    label: 'Texto',
    icon: 'pi pi-align-left',
    fields: [text('title', 'Título'), area('body', 'Contenido')],
    lists: [],
    defaults: () => ({ title: 'Título del bloque', body: 'Escribe aquí el contenido para tus visitantes.' }),
    defaultStyles: () => lightStyles()
  },
  image: {
    type: 'image',
    label: 'Imagen',
    icon: 'pi pi-image',
    fields: [
      text('title', 'Título'),
      image('imageUrl', 'Imagen'),
      text('alt', 'Texto alternativo (accesibilidad y SEO)'),
      text('caption', 'Leyenda')
    ],
    lists: [],
    defaults: () => ({
      title: 'Imagen destacada',
      imageUrl: 'https://placehold.co/960x420/4F46E5/FFFFFF?text=Tu+Imagen',
      alt: 'Imagen descriptiva',
      caption: ''
    }),
    defaultStyles: () => lightStyles()
  },
  footer: {
    type: 'footer',
    label: 'Pie de página',
    icon: 'pi pi-minus',
    fields: [
      text('brand', 'Nombre del negocio'),
      text('address', 'Dirección'),
      { key: 'phone', label: 'Teléfono', kind: 'phone', maxLength: 40 },
      text('copyright', 'Texto legal')
    ],
    lists: [],
    defaults: () => ({
      brand: 'Mi Negocio',
      address: 'Ciudad, País',
      phone: '+51 999 000 000',
      copyright: `© ${new Date().getFullYear()} Mi Negocio`
    }),
    defaultStyles: () => ({ padding: '2rem 2rem', backgroundColor: '#0f172a' })
  },
  canvas: {
    type: 'canvas',
    label: 'Lienzo libre (Stencils)',
    icon: 'pi pi-objects-column',
    // Edited in the canvas editor (canvas-editor/), not with schema fields.
    fields: [],
    lists: [],
    defaults: () => ({ ...emptyCanvas() }),
    defaultStyles: () => ({ padding: '2rem 1.5rem', backgroundColor: '#ffffff' })
  }
};

/** Palette order follows the canonical order of §3.10. */
export const SECTION_SCHEMAS: readonly SectionSchema[] = CANONICAL_SECTION_TYPES.map(t => SCHEMAS[t]);

export function getSectionSchema(type: string): SectionSchema | null {
  return isSectionType(type) ? SCHEMAS[type] : null;
}

export function isSectionType(value: unknown): value is SectionType {
  return typeof value === 'string' && (CANONICAL_SECTION_TYPES as readonly string[]).includes(value);
}

/**
 * Normalizes a list prop to an array of string records so it can be edited.
 * Accepts the legacy shapes the renderer tolerates (string[] or "a|b" strings).
 */
export function normalizeListItems(raw: unknown, list: ListDef): Record<string, string>[] {
  const firstKey = list.fields[0]?.key ?? 'title';
  let items: unknown[] = [];
  if (Array.isArray(raw)) {
    items = raw;
  } else if (typeof raw === 'string' && raw.trim()) {
    items = raw.split('|').map(s => s.trim()).filter(Boolean);
  }
  return items.map(item => {
    if (typeof item === 'string') {
      return { [firstKey]: item };
    }
    const record: Record<string, string> = {};
    if (item && typeof item === 'object') {
      for (const [k, v] of Object.entries(item as Record<string, unknown>)) {
        if (v !== undefined && v !== null) record[k] = String(v);
      }
    }
    return record;
  });
}
