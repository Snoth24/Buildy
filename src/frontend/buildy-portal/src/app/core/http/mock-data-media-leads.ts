/**
 * Mock Data - Media, Leads
 */

import { MediaFileDto, LeadDto } from '../models';

export const mockMediaFiles: MediaFileDto[] = [
  { id: 'media-1', tenantId: 'tenant-1', websiteId: 'site-1', fileName: 'hero.jpg', originalName: 'hero.jpg', mimeType: 'image/jpeg', size: 245000, width: 1920, height: 800, url: 'https://via.placeholder.com/1920x800/059669/FFFFFF?text=Hero', thumbnailUrl: 'https://via.placeholder.com/400x200/059669/FFFFFF?text=Hero', folder: 'hero', tags: ['hero'], alt: 'Hero', isPublic: true, uploadedBy: 'user-1', createdAt: '2024-10-01T10:00:00Z' },
  { id: 'media-2', tenantId: 'tenant-1', websiteId: 'site-1', fileName: 'about.jpg', originalName: 'about.jpg', mimeType: 'image/jpeg', size: 180000, width: 600, height: 400, url: 'https://via.placeholder.com/600x400/059669/FFFFFF?text=About', thumbnailUrl: 'https://via.placeholder.com/200x150/059669/FFFFFF?text=About', folder: 'about', tags: ['about'], alt: 'About', isPublic: true, uploadedBy: 'user-1', createdAt: '2024-10-01T10:00:00Z' }
];

export const mockLeads: LeadDto[] = [
  { id: 'lead-1', websiteId: 'site-1', pageId: 'page-1', formId: 'form-1', data: { nombre: 'María', email: 'maria@email.com', telefono: '55 1234 5678', mascota: 'Gato', servicio: 'Consulta' }, source: 'form', status: 'new', utmSource: 'google', utmMedium: 'organic', utmCampaign: 'vet-cdmx', referrer: 'https://google.com/', userAgent: 'Mozilla/5.0', ipAddress: '189.123.45.67', country: 'MX', createdAt: '2024-11-20T14:30:00Z', updatedAt: '2024-11-20T14:30:00Z' },
  { id: 'lead-2', websiteId: 'site-1', pageId: 'page-1', formId: 'form-1', data: { nombre: 'Carlos', email: 'carlos@email.com', telefono: '55 9876 5432', mascota: 'Perro', servicio: 'Vacunas' }, source: 'form', status: 'contacted', notes: 'Llamado', assignedTo: 'user-1', utmSource: 'facebook', utmMedium: 'social', referrer: 'https://facebook.com/', userAgent: 'Mozilla/5.0', ipAddress: '189.123.45.68', country: 'MX', createdAt: '2024-11-19T10:15:00Z', updatedAt: '2024-11-21T09:00:00Z' },
  { id: 'lead-3', websiteId: 'site-1', source: 'whatsapp', status: 'new', data: { telefono: '55 5555 5555', mensaje: '¿Urgencias?' }, utmSource: 'direct', referrer: 'https://wa.me/', userAgent: 'WhatsApp', ipAddress: '189.123.45.69', country: 'MX', createdAt: '2024-11-22T08:00:00Z', updatedAt: '2024-11-22T08:00:00Z' }
];