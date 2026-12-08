/**
 * Mock Data - Pages, Sections, Components
 */

import { PageDto } from '../models';

export const mockPages: PageDto[] = [
  {
    id: 'page-1',
    websiteId: 'site-1',
    title: 'Inicio',
    slug: '',
    description: 'Página principal',
    order: 0,
    isHome: true,
    isPublished: true,
    seo: {
      title: 'Mi Veterinaria | Clínica Veterinaria Integral',
      description: 'Cuidamos a tu mejor amigo con consultas, vacunas y urgencias 24/7.',
      keywords: ['veterinaria', 'mascotas', 'clínica'],
      ogTitle: 'Mi Veterinaria',
      ogDescription: 'Clínica veterinaria integral',
      ogType: 'website',
      twitterCard: 'summary_large_image',
      canonicalUrl: 'https://mi-veterinaria.buildy.local',
      robots: 'index, follow',
      noIndex: false,
      structuredData: {},
      customMetaTags: []
    },
    sections: [
      {
        id: 'sec-1',
        pageId: 'page-1',
        type: 'hero',
        order: 0,
        name: 'Portada principal',
        props: {
          badge: 'Atención 24/7',
          headline: 'Cuidamos a tu mejor amigo',
          subheadline: 'Medicina veterinaria preventiva, laboratorio y urgencias con calidez.',
          ctaText: 'Agendar cita',
          ctaHref: '#contacto',
          accentColor: '#059669'
        },
        styles: { padding: '4.5rem 2rem', backgroundColor: '#ecfdf5' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      },
      {
        id: 'sec-2',
        pageId: 'page-1',
        type: 'services',
        order: 1,
        name: 'Servicios',
        props: {
          title: 'Nuestros Servicios',
          subtitle: 'Atención integral para perros y gatos',
          items: [
            { title: 'Consulta Médica', description: 'Diagnóstico completo y preventivo.' },
            { title: 'Vacunación', description: 'Control de vacunas y desparasitación.' },
            { title: 'Estética Canina', description: 'Baño terapéutico y peluquería.' }
          ]
        },
        styles: { padding: '3.5rem 2rem', backgroundColor: '#ffffff' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      },
      {
        id: 'sec-3',
        pageId: 'page-1',
        type: 'form',
        order: 2,
        name: 'Formulario de citas',
        props: {
          title: 'Agenda una consulta',
          subtitle: 'Te confirmamos horario por WhatsApp o correo',
          submitText: 'Enviar solicitud'
        },
        styles: { padding: '3.5rem 2rem', backgroundColor: '#f8fafc' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      },
      {
        id: 'sec-4',
        pageId: 'page-1',
        type: 'whatsapp',
        order: 3,
        name: 'Botón de WhatsApp',
        props: {
          title: '¿Urgencia o consulta rápida?',
          body: 'Escríbenos directamente y te atendemos al instante.',
          phoneNumber: '51999123456',
          message: 'Hola, quiero agendar cita en Mi Veterinaria',
          buttonText: 'Escribir por WhatsApp'
        },
        styles: { padding: '3rem 2rem', backgroundColor: '#ecfdf5' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      },
      {
        id: 'sec-5',
        pageId: 'page-1',
        type: 'footer',
        order: 4,
        name: 'Pie de página',
        props: {
          brand: 'Mi Veterinaria',
          address: 'Av. Los Pinos 340',
          phone: '+51 999 123 456',
          copyright: '© 2026 Mi Veterinaria'
        },
        styles: { padding: '2.5rem 2rem', backgroundColor: '#0f172a' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      }
    ],
    createdAt: '2026-10-01T10:00:00Z',
    updatedAt: '2026-11-15T10:00:00Z',
    publishedAt: '2026-10-15T10:00:00Z'
  },
  {
    id: 'page-2',
    websiteId: 'site-1',
    title: 'Servicios',
    slug: 'servicios',
    description: 'Detalle de especialidades veterinarias',
    order: 1,
    isHome: false,
    isPublished: true,
    seo: {
      title: 'Servicios | Mi Veterinaria',
      description: 'Consultas, vacunas, laboratorio y estética para mascotas.',
      keywords: ['servicios veterinarios', 'vacunas'],
      robots: 'index, follow',
      noIndex: false,
      customMetaTags: []
    },
    sections: [
      {
        id: 'sec-2-1',
        pageId: 'page-2',
        type: 'text',
        order: 0,
        name: 'Descripción general',
        props: {
          title: 'Servicios Especializados',
          body: 'Contamos con laboratorio clínico propio y quirófano equipado.'
        },
        styles: { padding: '3.5rem 2rem', backgroundColor: '#ffffff' },
        components: [],
        isVisible: true,
        createdAt: '2026-10-01T10:00:00Z',
        updatedAt: '2026-11-15T10:00:00Z'
      }
    ],
    createdAt: '2026-10-01T10:00:00Z',
    updatedAt: '2026-11-10T10:00:00Z',
    publishedAt: '2026-10-15T10:00:00Z'
  },
  {
    id: 'page-4',
    websiteId: 'site-2',
    title: 'Inicio',
    slug: '',
    description: 'Página principal del portafolio',
    order: 0,
    isHome: true,
    isPublished: false,
    seo: {
      title: 'Mi Portafolio | Consultorio Profesional',
      description: 'Servicios profesionales y asesoría personalizada.',
      keywords: ['portafolio', 'consultoría'],
      robots: 'index, follow',
      noIndex: false,
      customMetaTags: []
    },
    sections: [
      {
        id: 'sec-4-1',
        pageId: 'page-4',
        type: 'hero',
        order: 0,
        name: 'Portada',
        props: {
          badge: 'Asesoría Especializada',
          headline: 'Impulsamos tus proyectos con estrategia',
          subheadline: 'Consultoría presencial y remota para emprendedores y pymes.',
          ctaText: 'Agendar llamada',
          ctaHref: '#contacto',
          accentColor: '#2563EB'
        },
        styles: { padding: '4.5rem 2rem', backgroundColor: '#eff6ff' },
        components: [],
        isVisible: true,
        createdAt: '2026-11-01T10:00:00Z',
        updatedAt: '2026-11-20T10:00:00Z'
      }
    ],
    createdAt: '2026-11-01T10:00:00Z',
    updatedAt: '2026-11-20T10:00:00Z'
  }
];
