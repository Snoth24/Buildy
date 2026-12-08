/**
 * Mock Data - Dashboard & Laby AI (aligned with Section 3.10)
 */

import { AiSiteDraftProposal, AiUsageDto, DashboardStatsDto } from '../models';

export const mockDashboardStats: DashboardStatsDto = {
  websites: {
    total: 2,
    published: 1,
    draft: 1,
    totalViews: 1250,
    totalLeads: 45,
    conversionRate: 3.6
  },
  leads: {
    total: 45,
    new: 12,
    contacted: 20,
    converted: 8,
    thisMonth: 15,
    lastMonth: 18,
    growth: -16.7
  },
  subscription: {
    planName: 'pro',
    planDisplayName: 'Pro',
    status: 'active',
    currentPeriodEnd: '2027-01-01T00:00:00Z',
    limits: {
      websites: 10,
      pagesPerWebsite: 50,
      storageMb: 2000,
      aiCreditsPerMonth: 100,
      customDomains: 1,
      teamMembers: 3,
      leadsPerMonth: 1000,
      formSubmissionsPerMonth: 10000
    },
    usage: {
      websites: { current: 2, limit: 10, percentage: 20 },
      storage: { current: 425, limit: 2000, percentage: 21 },
      aiCredits: { current: 12, limit: 100, percentage: 12 },
      leads: { current: 45, limit: 1000, percentage: 5 },
      teamMembers: { current: 1, limit: 3, percentage: 33 }
    }
  },
  aiUsage: {
    creditsUsed: 12,
    creditsLimit: 100,
    requestsCount: 8,
    byFeature: { 'site-draft': 8 }
  },
  storage: {
    usedMb: 425,
    limitMb: 2000,
    percentage: 21,
    byType: { images: 425 }
  },
  recentActivity: [
    {
      id: 'act-1',
      type: 'lead_captured',
      title: 'Nuevo lead capturado',
      description: 'María solicitó consulta veterinaria',
      entityType: 'lead',
      entityId: 'lead-1',
      userId: 'system',
      userName: 'Formulario Web',
      metadata: { source: 'form' },
      createdAt: '2026-12-04T18:00:00Z'
    },
    {
      id: 'act-2',
      type: 'website_published',
      title: 'Sitio publicado',
      description: 'Mi Veterinaria publicado en mi-veterinaria.buildy.local',
      entityType: 'website',
      entityId: 'site-1',
      userId: 'user-1',
      userName: 'Juan Pérez',
      metadata: {},
      createdAt: '2026-12-01T10:00:00Z'
    }
  ]
};

export const mockAiSiteDraftProposal: AiSiteDraftProposal = {
  businessName: 'Clínica Dental Sonríe',
  businessType: 'Salud y Odontología',
  designNotes:
    'Paleta limpia verde agua y azul profundo para transmitir higiene, confianza médica y calidez familiar.',
  seo: {
    title: 'Clínica Dental Sonríe | Odontología Integral y Estética',
    description:
      'Cuidamos tu sonrisa con ortodoncia, implantes y blanqueamiento dental con tecnología moderna.',
    keywords: ['clínica dental', 'odontología', 'ortodoncia', 'implantes dentales']
  },
  palette: {
    primary: '#0D9488',
    secondary: '#0F172A',
    accent: '#F59E0B',
    background: '#FFFFFF',
    text: '#1E293B'
  },
  pages: [
    {
      slug: '',
      title: 'Inicio',
      seo: {
        title: 'Inicio | Clínica Dental Sonríe',
        description: 'Agenda tu evaluación dental sin dolor hoy mismo.',
        keywords: ['dentista', 'evaluación dental']
      },
      sections: [
        {
          type: 'hero',
          title: 'Tu mejor sonrisa empieza hoy',
          body: 'Odontología moderna, cálida y sin dolor para toda la familia.',
          props: {
            ctaText: 'Agendar cita',
            ctaHref: '#contacto',
            badge: 'Atención Lun - Sáb'
          }
        },
        {
          type: 'services',
          title: 'Especialidades Odontológicas',
          body: 'Tratamientos integrales con equipamiento digital de última generación.',
          props: {
            items: 'Ortodoncia Invisible|Implantes Dentales|Blanqueamiento LED|Odontopediatría'
          }
        },
        {
          type: 'testimonials',
          title: 'Pacientes Felices',
          body: 'Más de 1,200 sonrisas transformadas en nuestra clínica.',
          props: {
            quote: 'Excelente atención, me explicaron todo el tratamiento con mucha paciencia.',
            author: 'Andrea G.'
          }
        },
        {
          type: 'form',
          title: 'Solicita tu cita',
          body: 'Déjanos tus datos y te confirmamos horario por WhatsApp.',
          props: {
            submitText: 'Reservar evaluación'
          }
        },
        {
          type: 'whatsapp',
          title: 'Escríbenos directo',
          body: '¿Tienes una urgencia dental? Contáctanos al instante.',
          props: {
            phoneNumber: '51999123456',
            buttonText: 'Chatear por WhatsApp'
          }
        },
        {
          type: 'footer',
          title: 'Clínica Dental Sonríe',
          body: 'Av. Salud 450, Lima · Lun a Sáb 9:00 - 20:00',
          props: {
            copyright: '© 2026 Clínica Dental Sonríe'
          }
        }
      ]
    },
    {
      slug: 'nosotros',
      title: 'Nosotros',
      seo: {
        title: 'Nuestro Equipo | Clínica Dental Sonríe',
        description: 'Conoce a nuestros especialistas certificados.',
        keywords: ['equipo médico', 'odontólogos']
      },
      sections: [
        {
          type: 'about',
          title: 'Más de 10 años cuidando sonrisas',
          body: 'Contamos con un equipo multidisciplinario enfocado en tu bienestar y prevención.',
          props: {
            highlight: '+10 años de experiencia'
          }
        },
        {
          type: 'cta',
          title: '¿Listo para tu evaluación?',
          body: 'Primera consulta con diagnóstico digital incluido.',
          props: {
            buttonText: 'Contactar ahora'
          }
        }
      ]
    }
  ]
};

export const mockAiUsage: AiUsageDto = {
  current: 12,
  maximum: 100,
  remaining: 88,
  resetsAt: '2027-01-01T00:00:00Z'
};
