/**
 * Mock Data - Plans (Free, Pro, Business - Section 6 / 3.3)
 */

import { PlanDto, PlanLimitsDto } from '../models';

const baseLimits: PlanLimitsDto = {
  websites: 1,
  pagesPerWebsite: 5,
  storageMb: 100,
  aiCreditsPerMonth: 10,
  customDomains: 0,
  teamMembers: 1,
  leadsPerMonth: 50,
  formSubmissionsPerMonth: 100
};

export const mockPlans: PlanDto[] = [
  {
    id: 'plan-free',
    name: 'free',
    displayName: 'Gratis',
    description: 'Ideal para emprender y publicar tu primer sitio en minutos',
    priceMonthly: 0,
    priceYearly: 0,
    currency: 'USD',
    features: [
      { id: 'f1', name: 'website_builder', displayName: 'Constructor visual drag & drop', isIncluded: true },
      { id: 'f2', name: 'subdomain', displayName: 'Subdominio gratuito .buildy.local', isIncluded: true },
      { id: 'f3', name: 'templates', displayName: 'Acceso a plantillas profesionales', isIncluded: true },
      { id: 'f4', name: 'whatsapp', displayName: 'Botón de WhatsApp integrado', isIncluded: true },
      { id: 'f5', name: 'leads', displayName: 'Hasta 50 leads por mes', isIncluded: true, limit: 50 },
      { id: 'f6', name: 'ai', displayName: '10 generaciones Laby AI / mes', isIncluded: true, limit: 10 },
      { id: 'f7', name: 'custom_domain', displayName: 'Dominio propio + SSL', isIncluded: false }
    ],
    // ObjectsPerWebsite (Stencils canvas) is configured for Free only, as in the API catalog.
    limits: { ...baseLimits, objectsPerWebsite: 400 },
    isPopular: false,
    isActive: true
  },
  {
    id: 'plan-pro',
    name: 'pro',
    displayName: 'Pro',
    description: 'Para negocios en crecimiento que buscan dominio propio y más capacidad',
    priceMonthly: 19,
    priceYearly: 190,
    currency: 'USD',
    features: [
      { id: 'f1', name: 'websites', displayName: 'Hasta 10 sitios web', isIncluded: true, limit: 10 },
      { id: 'f2', name: 'pages', displayName: 'Hasta 50 páginas por sitio', isIncluded: true, limit: 50 },
      { id: 'f3', name: 'storage', displayName: '2 GB de almacenamiento multimedia', isIncluded: true, limit: 2000 },
      { id: 'f4', name: 'custom_domain', displayName: '1 dominio propio con SSL', isIncluded: true, limit: 1 },
      { id: 'f5', name: 'leads', displayName: 'Hasta 1,000 leads / mes', isIncluded: true, limit: 1000 },
      { id: 'f6', name: 'ai', displayName: '100 generaciones Laby AI / mes', isIncluded: true, limit: 100 },
      { id: 'f7', name: 'seo', displayName: 'SEO completo + sitemap.xml', isIncluded: true }
    ],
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
    isPopular: true,
    isActive: true
  },
  {
    id: 'plan-business',
    name: 'business',
    displayName: 'Business',
    description: 'Para equipos, estudios y múltiples marcas',
    priceMonthly: 49,
    priceYearly: 490,
    currency: 'USD',
    features: [
      { id: 'f1', name: 'websites', displayName: 'Hasta 50 sitios web', isIncluded: true, limit: 50 },
      { id: 'f2', name: 'pages', displayName: 'Hasta 200 páginas por sitio', isIncluded: true, limit: 200 },
      { id: 'f3', name: 'storage', displayName: '10 GB de almacenamiento multimedia', isIncluded: true, limit: 10000 },
      { id: 'f4', name: 'custom_domain', displayName: '5 dominios propios con SSL', isIncluded: true, limit: 5 },
      { id: 'f5', name: 'leads', displayName: 'Hasta 10,000 leads / mes', isIncluded: true, limit: 10000 },
      { id: 'f6', name: 'ai', displayName: '500 generaciones Laby AI / mes', isIncluded: true, limit: 500 },
      { id: 'f7', name: 'team', displayName: 'Hasta 10 miembros en tu equipo', isIncluded: true, limit: 10 }
    ],
    limits: {
      websites: 50,
      pagesPerWebsite: 200,
      storageMb: 10000,
      aiCreditsPerMonth: 500,
      customDomains: 5,
      teamMembers: 10,
      leadsPerMonth: 10000,
      formSubmissionsPerMonth: 100000
    },
    isPopular: false,
    isActive: true
  }
];
