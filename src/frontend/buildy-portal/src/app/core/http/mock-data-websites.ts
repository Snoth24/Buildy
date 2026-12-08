/**
 * Mock Data - Websites
 */

import { WebsiteDto } from '../models';
import { mockTemplates } from './mock-data-templates-data';

export const mockWebsites: WebsiteDto[] = [
  {
    id: 'site-1',
    tenantId: 'tenant-1',
    name: 'Mi Veterinaria',
    slug: 'mi-veterinaria',
    description: 'Clínica veterinaria moderna con urgencias 24/7',
    templateId: 'tpl-vet',
    template: mockTemplates[0],
    globalStyles: mockTemplates[0].globalStyles,
    status: 'published',
    publishedUrl: 'https://mi-veterinaria.buildy.local',
    customDomain: 'miveterinaria.com',
    customDomainStatus: 'verified',
    customDomainVerificationToken: 'buildy-verify-vet-001',
    sslStatus: 'active',
    seo: {
      defaultTitle: 'Mi Veterinaria | Clínica Veterinaria Integral',
      defaultDescription: 'Clínica veterinaria moderna con consultas, vacunas y urgencias.',
      defaultKeywords: ['veterinaria', 'mascotas', 'urgencias'],
      twitterHandle: '@mivet',
      structuredData: {},
      robotsTxt: 'User-agent: *\nAllow: /\nSitemap: https://mi-veterinaria.buildy.local/sitemap.xml',
      customMetaTags: []
    },
    settings: {
      defaultLanguage: 'es',
      languages: ['es'],
      enableAnalytics: false,
      enableComments: false,
      maintenanceMode: false
    },
    pages: [
      {
        id: 'page-1',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        isPublished: true,
        sectionsCount: 5,
        updatedAt: '2026-11-15T10:00:00Z'
      },
      {
        id: 'page-2',
        title: 'Servicios',
        slug: 'servicios',
        order: 1,
        isHome: false,
        isPublished: true,
        sectionsCount: 1,
        updatedAt: '2026-11-10T10:00:00Z'
      }
    ],
    stats: {
      totalViews: 1250,
      uniqueVisitors: 890,
      totalLeads: 45,
      conversionRate: 3.6,
      avgSessionDuration: 145,
      topPages: [],
      viewsByDate: [],
      viewsByDevice: [],
      viewsByCountry: []
    },
    createdAt: '2026-10-01T10:00:00Z',
    updatedAt: '2026-11-15T10:00:00Z',
    publishedAt: '2026-10-15T10:00:00Z'
  },
  {
    id: 'site-2',
    tenantId: 'tenant-1',
    name: 'Mi Portafolio',
    slug: 'mi-portafolio',
    description: 'Consultorio profesional y asesoría independiente',
    templateId: 'tpl-consultorio',
    template: mockTemplates[2],
    globalStyles: mockTemplates[2].globalStyles,
    status: 'draft',
    seo: {
      defaultTitle: 'Mi Portafolio | Consultorio Profesional',
      defaultDescription: 'Asesoría profesional cercana y confiable.',
      defaultKeywords: ['portafolio', 'consultoría'],
      twitterHandle: '',
      structuredData: {},
      robotsTxt: 'User-agent: *\nAllow: /',
      customMetaTags: []
    },
    settings: {
      defaultLanguage: 'es',
      languages: ['es'],
      enableAnalytics: false,
      enableComments: false,
      maintenanceMode: false
    },
    pages: [
      {
        id: 'page-4',
        title: 'Inicio',
        slug: '',
        order: 0,
        isHome: true,
        isPublished: false,
        sectionsCount: 1,
        updatedAt: '2026-11-20T10:00:00Z'
      }
    ],
    stats: {
      totalViews: 0,
      uniqueVisitors: 0,
      totalLeads: 0,
      conversionRate: 0,
      avgSessionDuration: 0,
      topPages: [],
      viewsByDate: [],
      viewsByDevice: [],
      viewsByCountry: []
    },
    createdAt: '2026-11-01T10:00:00Z',
    updatedAt: '2026-11-20T10:00:00Z'
  }
];
