/**
 * Mock Data - Forms, WhatsApp
 */

import { FormDto, WhatsAppConfigDto } from '../models';

export const mockForms: FormDto[] = [
  {
    id: 'form-1', websiteId: 'site-1', pageId: 'page-1', sectionId: 'sec-5', componentId: 'comp-form-1',
    name: 'Contacto', fields: [
      { id: 'f1', type: 'text', label: 'Nombre', placeholder: 'Tu nombre', isRequired: true, order: 0, validation: { minLength: 2, maxLength: 100 } },
      { id: 'f2', type: 'email', label: 'Email', placeholder: 'tu@email.com', isRequired: true, order: 1, validation: { pattern: '^[^\\s@]+@[^\\s@]+\\.[^\\s@]+$' } },
      { id: 'f3', type: 'phone', label: 'Teléfono', placeholder: '55 1234 5678', isRequired: true, order: 2 },
      { id: 'f4', type: 'select', label: 'Mascota', placeholder: 'Selecciona', isRequired: true, order: 3, options: [{ label: 'Perro', value: 'perro' }, { label: 'Gato', value: 'gato' }] },
      { id: 'f5', type: 'textarea', label: 'Mensaje', placeholder: 'Cuéntanos...', isRequired: false, order: 4 }
    ],
    settings: { submitButtonText: 'Enviar', successMessage: '¡Gracias!', errorMessage: 'Error', sendEmailNotification: true, notificationEmails: ['info@vet.com'], sendWhatsappNotification: true, whatsappNumbers: ['525512345678'], enableHoneypot: true, enableRecaptcha: false, limitSubmissions: false },
    submissionsCount: 45, createdAt: '2024-10-01T10:00:00Z', updatedAt: '2024-10-01T10:00:00Z'
  }
];

export const mockWhatsAppConfig: WhatsAppConfigDto = {
  id: 'wa-1', websiteId: 'site-1', phoneNumber: '525512345678', defaultMessage: 'Hola, quiero agendar cita',
  buttonText: 'WhatsApp', buttonIcon: 'whatsapp', position: 'bottom-right', showOnMobile: true, showOnDesktop: true,
  prefillMessage: true, trackClicks: true, isActive: true, createdAt: '2024-10-01T10:00:00Z', updatedAt: '2024-10-01T10:00:00Z'
};