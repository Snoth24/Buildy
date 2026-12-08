/**
 * Mock Data - 5 Professional Multi-Page Business Templates (Tarea 8)
 * Uses all SectionTypes from Section 3.10:
 * hero, about, services, gallery, testimonials, contact, form, cta, whatsapp, text, image, footer
 */

import { SectionType, TemplateDto, TemplateSectionDto } from '../models';
import { baseGlobalStyles, baseSeoDefaults } from './mock-data-templates';

function makeSection(
  templateId: string,
  pageKey: string,
  order: number,
  type: SectionType,
  name: string,
  props: Record<string, unknown>,
  backgroundColor = '#ffffff'
): TemplateSectionDto {
  return {
    id: `${templateId}-${pageKey}-sec-${order}`,
    type,
    order,
    name,
    props,
    styles: {
      padding: type === 'hero' ? '4.5rem 2rem' : type === 'footer' ? '2.5rem 2rem' : '3.5rem 2rem',
      backgroundColor
    },
    components: []
  };
}

function buildPaletteStyles(primaryHex: string, secondaryHex: string, accentHex: string) {
  return {
    ...baseGlobalStyles,
    colors: {
      ...baseGlobalStyles.colors,
      primary: { ...baseGlobalStyles.colors.primary, 500: primaryHex, 600: primaryHex },
      secondary: { ...baseGlobalStyles.colors.secondary, 500: secondaryHex, 600: secondaryHex },
      accent: { ...baseGlobalStyles.colors.accent, 500: accentHex, 600: accentHex },
      text: { ...baseGlobalStyles.colors.text, link: primaryHex }
    }
  };
}

export const mockTemplates: TemplateDto[] = [
  {
    id: 'tpl-vet',
    name: 'veterinaria-moderna',
    displayName: 'Veterinaria Moderna',
    description: 'Clínicas veterinarias, consultas, vacunas, urgencias 24h y reserva de citas.',
    category: 'medical',
    tags: ['veterinaria', 'mascotas', 'clínica'],
    previewImageUrl: 'https://placehold.co/800x500/059669/FFFFFF?text=Huellitas+Vet',
    thumbnailUrl: 'https://placehold.co/400x260/059669/FFFFFF?text=Veterinaria+Moderna',
    isSystem: true,
    isActive: true,
    version: '1.0.0',
    author: 'Buildy Team',
    requiredPlan: 'free',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    globalStyles: buildPaletteStyles('#059669', '#0F766E', '#F59E0B'),
    seoDefaults: {
      ...baseSeoDefaults,
      defaultTitle: 'Huellitas Vet | Clínica Veterinaria Integral',
      defaultDescription: 'Cuidamos la salud y felicidad de tu mascota con consultas, vacunas y estética.',
      defaultKeywords: ['veterinaria', 'mascotas', 'urgencias veterinarias']
    },
    pages: [
      {
        id: 'tpl-vet-home',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        seo: { ...baseSeoDefaults, defaultTitle: 'Inicio | Huellitas Vet', defaultDescription: 'Atención veterinaria cálida y profesional.' },
        sections: [
          makeSection('tpl-vet', 'home', 0, 'hero', 'Portada principal', {
            badge: 'Atención 24/7',
            headline: 'Cuidamos a quien más quieres',
            subheadline: 'Medicina preventiva, laboratorio clínico, cirugía y peluquería para perros y gatos.',
            ctaText: 'Agendar cita',
            ctaHref: '#contacto',
            secondaryCtaText: 'Ver servicios',
            secondaryCtaHref: '#servicios',
            accentColor: '#059669'
          }, '#ecfdf5'),
          makeSection('tpl-vet', 'home', 1, 'services', 'Servicios Veterinarios', {
            title: 'Nuestros Servicios',
            subtitle: 'Todo en un solo lugar para el bienestar de tu mascota',
            items: [
              { title: 'Consulta General', description: 'Diagnóstico integral y plan de salud.' },
              { title: 'Vacunación y Desparasitación', description: 'Esquemas completos para cachorros y adultos.' },
              { title: 'Baño y Peluquería', description: 'Estética con productos hipoalergénicos.' }
            ]
          }),
          makeSection('tpl-vet', 'home', 2, 'gallery', 'Instalaciones', {
            title: 'Conoce nuestra clínica',
            items: [
              { caption: 'Consultorio equipado', imageUrl: 'https://placehold.co/600x400/10B981/FFFFFF?text=Consultorio' },
              { caption: 'Área de estética', imageUrl: 'https://placehold.co/600x400/059669/FFFFFF?text=Estetica' },
              { caption: 'Hospitalización', imageUrl: 'https://placehold.co/600x400/047857/FFFFFF?text=Hospitalizacion' }
            ]
          }, '#f8fafc'),
          makeSection('tpl-vet', 'home', 3, 'testimonials', 'Reseñas', {
            title: 'Lo que dicen las familias',
            items: [
              { author: 'Lucía M.', role: 'Mamá de Toby', quote: 'Salvaron a mi perrito en una emergencia nocturna, atención increíble.' },
              { author: 'Carlos R.', role: 'Papá de Michi', quote: 'Muy puntuales y siempre explican cada detalle.' }
            ]
          }),
          makeSection('tpl-vet', 'home', 4, 'form', 'Reserva tu cita', {
            title: 'Agenda una consulta',
            subtitle: 'Te confirmamos disponibilidad en menos de 15 minutos',
            submitText: 'Solicitar cita'
          }, '#f8fafc'),
          makeSection('tpl-vet', 'home', 5, 'whatsapp', 'Urgencias WhatsApp', {
            title: '¿Necesitas orientación inmediata?',
            body: 'Escríbenos directo por WhatsApp para consultas o urgencias.',
            phoneNumber: '51999111222',
            message: 'Hola Huellitas Vet, quiero agendar una consulta',
            buttonText: 'Chatear por WhatsApp'
          }, '#ecfdf5'),
          makeSection('tpl-vet', 'home', 6, 'footer', 'Pie de página', {
            brand: 'Huellitas Vet',
            address: 'Av. Los Pinos 340 · Lun - Dom',
            phone: '+51 999 111 222',
            copyright: '© 2026 Huellitas Vet'
          }, '#0f172a')
        ]
      },
      {
        id: 'tpl-vet-services',
        title: 'Servicios',
        slug: 'servicios',
        order: 1,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Servicios | Huellitas Vet', defaultDescription: 'Consultas, cirugías y estética veterinaria.' },
        sections: [
          makeSection('tpl-vet', 'services', 0, 'text', 'Introducción', {
            title: 'Especialidades Veterinarias',
            body: 'Contamos con laboratorio propio, ecografía y quirófano monitoreado para diagnósticos rápidos.'
          }),
          makeSection('tpl-vet', 'services', 1, 'cta', 'Llamado a la acción', {
            title: 'Primera evaluación preventiva',
            body: 'Incluye control de peso, revisión dental y cartilla digital.',
            buttonText: 'Reservar ahora',
            buttonHref: '#contacto',
            accentColor: '#059669'
          }, '#ecfdf5')
        ]
      },
      {
        id: 'tpl-vet-about',
        title: 'Nosotros',
        slug: 'nosotros',
        order: 2,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Nosotros | Huellitas Vet', defaultDescription: 'Conoce a nuestro equipo médico veterinario.' },
        sections: [
          makeSection('tpl-vet', 'about', 0, 'about', 'Nuestro equipo', {
            title: 'Equipo apasionado por los animales',
            body: 'Más de 8 años acompañando familias con veterinarios certificados y trato libre de estrés.',
            highlight: '+5,000 mascotas atendidas'
          }, '#f8fafc')
        ]
      },
      {
        id: 'tpl-vet-contact',
        title: 'Contacto',
        slug: 'contacto',
        order: 3,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Contacto | Huellitas Vet', defaultDescription: 'Ubicación, horarios y formulario de contacto.' },
        sections: [
          makeSection('tpl-vet', 'contact', 0, 'contact', 'Datos de contacto', {
            title: 'Encuéntranos',
            address: 'Av. Los Pinos 340, Miraflores',
            phone: '+51 999 111 222',
            email: 'citas@huellitasvet.com',
            hours: 'Lunes a Domingo: 8:00 - 22:00'
          }),
          makeSection('tpl-vet', 'contact', 1, 'form', 'Formulario', {
            title: 'Envíanos un mensaje',
            submitText: 'Enviar mensaje'
          }, '#f8fafc')
        ]
      }
    ]
  },
  {
    id: 'tpl-restaurant',
    name: 'restaurante-sabor',
    displayName: 'Restaurante Sabor',
    description: 'Restaurantes, cafeterías y bares con carta digital, galería y reservas por WhatsApp.',
    category: 'restaurant',
    tags: ['restaurante', 'gastronomía', 'menú', 'reservas'],
    previewImageUrl: 'https://placehold.co/800x500/DC2626/FFFFFF?text=Sabores+del+Sur',
    thumbnailUrl: 'https://placehold.co/400x260/DC2626/FFFFFF?text=Restaurante+Sabor',
    isSystem: true,
    isActive: true,
    version: '1.0.0',
    author: 'Buildy Team',
    requiredPlan: 'free',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    globalStyles: buildPaletteStyles('#DC2626', '#1E293B', '#F59E0B'),
    seoDefaults: {
      ...baseSeoDefaults,
      defaultTitle: 'Sabores del Sur | Cocina Tradicional Contemporánea',
      defaultDescription: 'Disfruta nuestra carta de autor, parrillas y reservas en línea.',
      defaultKeywords: ['restaurante', 'comida', 'reservas', 'menú']
    },
    pages: [
      {
        id: 'tpl-rest-home',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        seo: { ...baseSeoDefaults, defaultTitle: 'Sabores del Sur | Restaurante', defaultDescription: 'Cocina artesanal con ingredientes frescos todos los días.' },
        sections: [
          makeSection('tpl-restaurant', 'home', 0, 'hero', 'Portada', {
            badge: 'Cocina de Autor',
            headline: 'El verdadero sabor de casa, elevado',
            subheadline: 'Ingredientes de temporada, brasas lentas y coctelería botánica en un ambiente acogedor.',
            ctaText: 'Reservar mesa',
            ctaHref: '#contacto',
            secondaryCtaText: 'Ver la carta',
            secondaryCtaHref: '#carta',
            accentColor: '#DC2626'
          }, '#fef2f2'),
          makeSection('tpl-restaurant', 'home', 1, 'services', 'Platos Destacados', {
            title: 'Nuestra Carta',
            subtitle: 'Especialidades recomendadas por el chef',
            items: [
              { title: 'Lomo a la Brasa', description: 'Corte madurado con papas nativas y chimichurri.' },
              { title: 'Ceviche Clásico', description: 'Pesca del día marinada al momento en limón sutil.' },
              { title: 'Risotto de Hongos', description: 'Arroz arborio cremoso con trufa y parmesano.' }
            ]
          }),
          makeSection('tpl-restaurant', 'home', 2, 'image', 'Ambiente', {
            title: 'Un espacio para compartir',
            imageUrl: 'https://placehold.co/960x420/B91C1C/FFFFFF?text=Salon+Principal',
            alt: 'Salón principal del restaurante Sabores del Sur',
            caption: 'Terraza y salón principal disponibles para eventos.'
          }, '#fff7ed'),
          makeSection('tpl-restaurant', 'home', 3, 'form', 'Reserva de mesa', {
            title: 'Reserva tu mesa',
            subtitle: 'Para grupos mayores a 8 personas escríbenos por WhatsApp',
            submitText: 'Confirmar reserva'
          }),
          makeSection('tpl-restaurant', 'home', 4, 'whatsapp', 'Pedidos y Reservas', {
            title: 'Delivery y reservas rápidas',
            body: 'Haz tu pedido o reserva tu mesa en segundos.',
            phoneNumber: '51998222333',
            message: 'Hola, quiero reservar una mesa en Sabores del Sur',
            buttonText: 'Pedir / Reservar por WhatsApp'
          }, '#fef2f2'),
          makeSection('tpl-restaurant', 'home', 5, 'footer', 'Pie de página', {
            brand: 'Sabores del Sur',
            address: 'Calle Gastronomía 120 · Mar - Dom 12:00 - 23:00',
            phone: '+51 998 222 333',
            copyright: '© 2026 Sabores del Sur'
          }, '#1e293b')
        ]
      },
      {
        id: 'tpl-rest-carta',
        title: 'Carta',
        slug: 'carta',
        order: 1,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Carta | Sabores del Sur', defaultDescription: 'Entradas, fondos, postres y bebidas.' },
        sections: [
          makeSection('tpl-restaurant', 'carta', 0, 'services', 'Categorías del Menú', {
            title: 'Carta Completa',
            items: [
              { title: 'Entradas Frías y Calientes', description: 'Causas, tiraditos y anticuchos al carbón.' },
              { title: 'Fondos y Parrillas', description: 'Cortes selectos, arroces y pastas artesanales.' },
              { title: 'Postres de la Casa', description: 'Suspiro clásico, tarta de chocolate y helados.' }
            ]
          })
        ]
      },
      {
        id: 'tpl-rest-about',
        title: 'Nosotros',
        slug: 'nosotros',
        order: 2,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Historia | Sabores del Sur', defaultDescription: 'Conoce la historia de nuestra cocina.' },
        sections: [
          makeSection('tpl-restaurant', 'about', 0, 'about', 'Nuestra historia', {
            title: 'Tradición familiar desde 2016',
            body: 'Trabajamos directamente con productores locales para ofrecer frescura en cada plato.',
            highlight: 'Ingredientes 100% de temporada'
          }, '#fff7ed')
        ]
      },
      {
        id: 'tpl-rest-contact',
        title: 'Reservas',
        slug: 'reservas',
        order: 3,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Reservas | Sabores del Sur', defaultDescription: 'Dirección, horarios y reservas de mesas.' },
        sections: [
          makeSection('tpl-restaurant', 'reservas', 0, 'contact', 'Ubicación', {
            title: 'Visítanos',
            address: 'Calle Gastronomía 120, Barranco',
            phone: '+51 998 222 333',
            hours: 'Martes a Domingo: 12:00 - 23:00'
          }),
          makeSection('tpl-restaurant', 'reservas', 1, 'form', 'Formulario de reserva', {
            title: 'Reserva en línea',
            submitText: 'Solicitar mesa'
          }, '#fef2f2')
        ]
      }
    ]
  },
  {
    id: 'tpl-consultorio',
    name: 'consultorio-profesional',
    displayName: 'Consultorio Profesional',
    description: 'Ideal para médicos, psicólogos, abogados, contadores y consultores independientes.',
    category: 'business',
    tags: ['consultorio', 'profesional', 'citas', 'servicios'],
    previewImageUrl: 'https://placehold.co/800x500/2563EB/FFFFFF?text=Consultorio+Pro',
    thumbnailUrl: 'https://placehold.co/400x260/2563EB/FFFFFF?text=Consultorio+Profesional',
    isSystem: true,
    isActive: true,
    version: '1.0.0',
    author: 'Buildy Team',
    requiredPlan: 'free',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    globalStyles: buildPaletteStyles('#2563EB', '#1E3A8A', '#0EA5E9'),
    seoDefaults: {
      ...baseSeoDefaults,
      defaultTitle: 'Consultorio Dr. Mendoza | Atención Presencial y Online',
      defaultDescription: 'Agenda tu consulta personalizada con respaldo profesional y confidencialidad.',
      defaultKeywords: ['consultorio', 'consulta online', 'profesional independiente']
    },
    pages: [
      {
        id: 'tpl-cons-home',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        seo: { ...baseSeoDefaults, defaultTitle: 'Consultorio Dr. Mendoza', defaultDescription: 'Atención profesional personalizada.' },
        sections: [
          makeSection('tpl-consultorio', 'home', 0, 'hero', 'Presentación', {
            badge: 'Consulta Presencial y Online',
            headline: 'Acompañamiento profesional cercano y confiable',
            subheadline: 'Evaluación integral, diagnóstico claro y seguimiento continuo adaptado a tus objetivos.',
            ctaText: 'Agendar sesión',
            ctaHref: '#contacto',
            accentColor: '#2563EB'
          }, '#eff6ff'),
          makeSection('tpl-consultorio', 'home', 1, 'services', 'Áreas de atención', {
            title: 'Cómo puedo ayudarte',
            items: [
              { title: 'Evaluación Inicial', description: 'Sesión de 50 minutos para diagnóstico y plan de trabajo.' },
              { title: 'Seguimiento Quincenal', description: 'Acompañamiento presencial o por videollamada.' },
              { title: 'Informes Especializados', description: 'Documentación clara y orientada a resultados.' }
            ]
          }),
          makeSection('tpl-consultorio', 'home', 2, 'testimonials', 'Testimonios', {
            title: 'Experiencia de pacientes',
            items: [
              { author: 'Sofía T.', role: 'Consulta Online', quote: 'Desde la primera sesión sentí claridad y confianza.' },
              { author: 'Javier P.', role: 'Consulta Presencial', quote: 'Excelente trato humano y seguimiento puntual.' }
            ]
          }, '#f8fafc'),
          makeSection('tpl-consultorio', 'home', 3, 'form', 'Solicitud de cita', {
            title: 'Agenda tu cita',
            submitText: 'Solicitar horario'
          }),
          makeSection('tpl-consultorio', 'home', 4, 'footer', 'Pie de página', {
            brand: 'Consultorio Dr. Mendoza',
            address: 'Torre Médica Central, Of. 402',
            phone: '+51 997 333 444',
            copyright: '© 2026 Consultorio Dr. Mendoza'
          }, '#0f172a')
        ]
      },
      {
        id: 'tpl-cons-esp',
        title: 'Especialidades',
        slug: 'especialidades',
        order: 1,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Especialidades | Consultorio Dr. Mendoza', defaultDescription: 'Servicios de atención presencial y teleconsulta.' },
        sections: [
          makeSection('tpl-consultorio', 'especialidades', 0, 'text', 'Metodología', {
            title: 'Enfoque basado en evidencia',
            body: 'Cada sesión incluye plan de acción claro, materiales de apoyo y seguimiento entre citas.'
          }),
          makeSection('tpl-consultorio', 'especialidades', 1, 'cta', 'Primera cita', {
            title: 'Reserva tu evaluación',
            body: 'Horarios flexibles de lunes a sábado.',
            buttonText: 'Agendar ahora',
            buttonHref: '#contacto',
            accentColor: '#2563EB'
          }, '#eff6ff')
        ]
      },
      {
        id: 'tpl-cons-about',
        title: 'Trayectoria',
        slug: 'trayectoria',
        order: 2,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Trayectoria | Consultorio Dr. Mendoza', defaultDescription: 'Formación académica y experiencia clínica.' },
        sections: [
          makeSection('tpl-consultorio', 'trayectoria', 0, 'about', 'Sobre mí', {
            title: 'Dr. Ricardo Mendoza',
            body: 'Especialista con más de 12 años de práctica clínica y formación continua internacional.',
            highlight: 'Colegiatura Profesional Verificada'
          })
        ]
      },
      {
        id: 'tpl-cons-contact',
        title: 'Citas',
        slug: 'citas',
        order: 3,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Citas | Consultorio Dr. Mendoza', defaultDescription: 'Agenda tu cita presencial o por videollamada.' },
        sections: [
          makeSection('tpl-consultorio', 'citas', 0, 'contact', 'Consultorio', {
            title: 'Ubicación y Horarios',
            address: 'Torre Médica Central, Of. 402',
            phone: '+51 997 333 444',
            email: 'citas@drmendoza.com',
            hours: 'Lunes a Sábado: 9:00 - 20:00'
          }),
          makeSection('tpl-consultorio', 'citas', 1, 'whatsapp', 'Confirmación rápida', {
            title: 'Consulta disponibilidad por WhatsApp',
            body: 'Respuestas en horario de atención.',
            phoneNumber: '51997333444',
            message: 'Hola, deseo agendar una consulta',
            buttonText: 'Consultar horarios'
          }, '#eff6ff')
        ]
      }
    ]
  },
  {
    id: 'tpl-technical',
    name: 'servicios-tecnicos',
    displayName: 'Servicios Técnicos Pro',
    description: 'Para electricistas, gasfiteros, técnicos HVAC, soporte IT y mantenimiento.',
    category: 'services',
    tags: ['servicios técnicos', 'mantenimiento', 'reparaciones', 'cotizaciones'],
    previewImageUrl: 'https://placehold.co/800x500/EA580C/FFFFFF?text=TecniHogar+Pro',
    thumbnailUrl: 'https://placehold.co/400x260/EA580C/FFFFFF?text=Servicios+Tecnicos',
    isSystem: true,
    isActive: true,
    version: '1.0.0',
    author: 'Buildy Team',
    requiredPlan: 'free',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    globalStyles: buildPaletteStyles('#EA580C', '#1E293B', '#FACC15'),
    seoDefaults: {
      ...baseSeoDefaults,
      defaultTitle: 'TecniHogar Pro | Mantenimiento y Reparaciones Garantizadas',
      defaultDescription: 'Técnicos certificados a domicilio para electricidad, aire acondicionado y gasfitería.',
      defaultKeywords: ['servicio técnico', 'electricista', 'aire acondicionado', 'gasfitero']
    },
    pages: [
      {
        id: 'tpl-tech-home',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        seo: { ...baseSeoDefaults, defaultTitle: 'TecniHogar Pro | Servicios Técnicos', defaultDescription: 'Atención rápida a domicilio con garantía escrita.' },
        sections: [
          makeSection('tpl-technical', 'home', 0, 'hero', 'Portada', {
            badge: 'Garantía 90 días',
            headline: 'Soluciones técnicas rápidas y garantizadas',
            subheadline: 'Electricidad, climatización HVAC, gasfitería y mantenimiento preventivo para hogares y oficinas.',
            ctaText: 'Pedir cotización',
            ctaHref: '#contacto',
            accentColor: '#EA580C'
          }, '#fff7ed'),
          makeSection('tpl-technical', 'home', 1, 'services', 'Especialidades', {
            title: 'Servicios a Domicilio',
            items: [
              { title: 'Electricidad Residencial y Comercial', description: 'Tableros, luminarias y detección de fallas.' },
              { title: 'Aire Acondicionado (HVAC)', description: 'Instalación, recarga y mantenimiento.' },
              { title: 'Gasfitería Integral', description: 'Detección de fugas, bombas y grifería.' }
            ]
          }),
          makeSection('tpl-technical', 'home', 2, 'cta', 'Emergencias', {
            title: '¿Falla urgente hoy?',
            body: 'Llegamos en menos de 60 minutos en zonas céntricas.',
            buttonText: 'Llamar o escribir ahora',
            buttonHref: '#contacto',
            accentColor: '#EA580C'
          }, '#ffedd5'),
          makeSection('tpl-technical', 'home', 3, 'form', 'Cotizar trabajo', {
            title: 'Solicita tu presupuesto sin costo',
            submitText: 'Enviar solicitud'
          }),
          makeSection('tpl-technical', 'home', 4, 'whatsapp', 'WhatsApp Directo', {
            title: 'Cotiza enviando una foto del problema',
            body: 'Nuestro técnico te responde con un estimado al instante.',
            phoneNumber: '51996444555',
            message: 'Hola TecniHogar Pro, necesito una cotización técnica',
            buttonText: 'Cotizar por WhatsApp'
          }, '#fff7ed'),
          makeSection('tpl-technical', 'home', 5, 'footer', 'Pie de página', {
            brand: 'TecniHogar Pro',
            address: 'Cobertura Metropolitana · Atención 24h',
            phone: '+51 996 444 555',
            copyright: '© 2026 TecniHogar Pro'
          }, '#1e293b')
        ]
      },
      {
        id: 'tpl-tech-projects',
        title: 'Proyectos',
        slug: 'proyectos',
        order: 1,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Proyectos | TecniHogar Pro', defaultDescription: 'Instalaciones y mantenimientos recientes.' },
        sections: [
          makeSection('tpl-technical', 'proyectos', 0, 'gallery', 'Trabajos realizados', {
            title: 'Casos recientes',
            items: [
              { caption: 'Instalación tablero eléctrico', imageUrl: 'https://placehold.co/600x400/EA580C/FFFFFF?text=Tablero+Electrico' },
              { caption: 'Mantenimiento HVAC oficina', imageUrl: 'https://placehold.co/600x400/C2410C/FFFFFF?text=Climatizacion+HVAC' }
            ]
          })
        ]
      },
      {
        id: 'tpl-tech-quote',
        title: 'Cotizar',
        slug: 'cotizar',
        order: 2,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Cotizar | TecniHogar Pro', defaultDescription: 'Pide tu presupuesto sin compromiso.' },
        sections: [
          makeSection('tpl-technical', 'cotizar', 0, 'contact', 'Cobertura', {
            title: 'Zonas de atención',
            address: 'Toda el área metropolitana',
            phone: '+51 996 444 555',
            hours: 'Lunes a Domingo 24 horas'
          }),
          makeSection('tpl-technical', 'cotizar', 1, 'form', 'Formulario de presupuesto', {
            title: 'Cuéntanos qué necesitas reparar',
            submitText: 'Recibir cotización'
          }, '#fff7ed')
        ]
      }
    ]
  },
  {
    id: 'tpl-local-shop',
    name: 'tienda-barrio',
    displayName: 'Tienda de Barrio',
    description: 'Bodegas, minimarkets, panaderías y comercios locales con pedidos por WhatsApp.',
    category: 'retail',
    tags: ['tienda', 'bodega', 'minimarket', 'delivery local'],
    previewImageUrl: 'https://placehold.co/800x500/7C3AED/FFFFFF?text=Bodega+La+Esquina',
    thumbnailUrl: 'https://placehold.co/400x260/7C3AED/FFFFFF?text=Tienda+de+Barrio',
    isSystem: true,
    isActive: true,
    version: '1.0.0',
    author: 'Buildy Team',
    requiredPlan: 'free',
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    globalStyles: buildPaletteStyles('#7C3AED', '#4C1D95', '#F59E0B'),
    seoDefaults: {
      ...baseSeoDefaults,
      defaultTitle: 'Bodega La Esquina | Productos Frescos y Delivery Vecinal',
      defaultDescription: 'Abarrotes, panadería artesanal, frutas y bebidas directo a tu puerta en minutos.',
      defaultKeywords: ['bodega', 'minimarket', 'delivery', 'abarrotes']
    },
    pages: [
      {
        id: 'tpl-shop-home',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        seo: { ...baseSeoDefaults, defaultTitle: 'Bodega La Esquina | Tu tienda de confianza', defaultDescription: 'Abierto todos los días con delivery gratis en el barrio.' },
        sections: [
          makeSection('tpl-local-shop', 'home', 0, 'hero', 'Portada', {
            badge: 'Delivery Gratis en el Barrio',
            headline: 'Todo fresco, cerca de ti y al mejor precio',
            subheadline: 'Pan caliente cada mañana, abarrotes esenciales, lácteos y bebidas frías listas para llevar.',
            ctaText: 'Hacer pedido por WhatsApp',
            ctaHref: '#contacto',
            accentColor: '#7C3AED'
          }, '#f5f3ff'),
          makeSection('tpl-local-shop', 'home', 1, 'services', 'Categorías', {
            title: '¿Qué encuentras hoy?',
            items: [
              { title: 'Panadería y Desayunos', description: 'Pan francés, empanadas y café recién pasado.' },
              { title: 'Frutas y Verduras', description: 'Selección fresca todas las mañanas.' },
              { title: 'Abarrotes y Bebidas', description: 'Precios justos y promociones semanales.' }
            ]
          }),
          makeSection('tpl-local-shop', 'home', 2, 'contact', 'Horarios y ubicación', {
            title: 'Visítanos',
            address: 'Jr. Comercio 210, Esquina Parque Central',
            phone: '+51 995 555 666',
            hours: 'Todos los días de 7:00 a 22:00'
          }, '#f8fafc'),
          makeSection('tpl-local-shop', 'home', 3, 'whatsapp', 'Lista de pedido', {
            title: 'Envíanos tu lista por WhatsApp',
            body: 'Preparamos tu bolsa para recojo en tienda o delivery en 25 minutos.',
            phoneNumber: '51995555666',
            message: 'Hola Bodega La Esquina, quiero hacer un pedido',
            buttonText: 'Enviar pedido por WhatsApp'
          }, '#f5f3ff'),
          makeSection('tpl-local-shop', 'home', 4, 'footer', 'Pie de página', {
            brand: 'Bodega La Esquina',
            address: 'Jr. Comercio 210 · Yape / Plin / Efectivo',
            phone: '+51 995 555 666',
            copyright: '© 2026 Bodega La Esquina'
          }, '#1e1b4b')
        ]
      },
      {
        id: 'tpl-shop-products',
        title: 'Productos',
        slug: 'productos',
        order: 1,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Productos | Bodega La Esquina', defaultDescription: 'Catálogo de productos frescos y ofertas de la semana.' },
        sections: [
          makeSection('tpl-local-shop', 'productos', 0, 'gallery', 'Destacados de la semana', {
            title: 'Productos frescos del día',
            items: [
              { caption: 'Panadería recién horneada', imageUrl: 'https://placehold.co/600x400/7C3AED/FFFFFF?text=Panaderia' },
              { caption: 'Frutas de estación', imageUrl: 'https://placehold.co/600x400/6D28D9/FFFFFF?text=Frutas+Frescas' }
            ]
          })
        ]
      },
      {
        id: 'tpl-shop-contact',
        title: 'Ubicación',
        slug: 'ubicacion',
        order: 2,
        isHome: false,
        seo: { ...baseSeoDefaults, defaultTitle: 'Ubicación | Bodega La Esquina', defaultDescription: 'Cómo llegar y pedidos a domicilio.' },
        sections: [
          makeSection('tpl-local-shop', 'ubicacion', 0, 'contact', 'Dónde estamos', {
            title: 'Bodega La Esquina',
            address: 'Jr. Comercio 210, Esquina Parque Central',
            phone: '+51 995 555 666',
            hours: 'Lunes a Domingo 7:00 - 22:00'
          }),
          makeSection('tpl-local-shop', 'ubicacion', 1, 'form', 'Pedidos programados', {
            title: '¿Quieres programar un pedido?',
            submitText: 'Enviar lista'
          }, '#f5f3ff')
        ]
      }
    ]
  }
];
