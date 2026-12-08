/**
 * Safe Section Renderer (Tareas 9, 10, 12, 15)
 * Renders all 12 SectionTypes from Section 3.10 without innerHTML injection.
 * Supports interactive public Lead form submission and WhatsApp click-to-chat.
 */

import { Component, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { SectionDto, WhatsAppConfigDto } from '../../core/models';
import { CanvasRendererComponent } from '../canvas-renderer/canvas-renderer.component';
import { buildWhatsAppLink, sanitizeColor, sanitizeSafeUrl, sanitizeSpacing } from '../../core/utils/sanitizer.util';

export interface PublicFormSubmitEvent {
  sectionId: string;
  data: Record<string, string>;
}

@Component({
  selector: 'app-section-renderer',
  standalone: true,
  imports: [FormsModule, ButtonModule, InputTextModule, TextareaModule, CanvasRendererComponent],
  template: `
    <div
      class="sec-wrapper"
      [style.backgroundColor]="backgroundColor()"
      [style.padding]="padding()"
    >
      @switch (section().type) {
        @case ('hero') {
          <div class="sec-hero">
            @if (str('badge')) {
              <span class="hero-badge" [style.background]="accentColor()">{{ str('badge') }}</span>
            }
            <h1>{{ str('headline') || str('title') || 'Título principal' }}</h1>
            <p class="hero-sub">{{ str('subheadline') || str('body') }}</p>
            <div class="hero-actions">
              @if (str('ctaText')) {
                <a
                  class="btn-primary"
                  [href]="safeUrl(str('ctaHref'), '#contacto')"
                  [style.background]="accentColor()"
                >
                  {{ str('ctaText') }}
                </a>
              }
              @if (str('secondaryCtaText')) {
                <a class="btn-secondary" [href]="safeUrl(str('secondaryCtaHref'), '#servicios')">
                  {{ str('secondaryCtaText') }}
                </a>
              }
            </div>
          </div>
        }

        @case ('about') {
          <div class="sec-container">
            <h2>{{ str('title') || 'Sobre nosotros' }}</h2>
            <p class="sec-body">{{ str('body') }}</p>
            @if (str('highlight')) {
              <div class="highlight-pill">{{ str('highlight') }}</div>
            }
          </div>
        }

        @case ('services') {
          <div class="sec-container">
            <h2>{{ str('title') || 'Nuestros Servicios' }}</h2>
            @if (str('subtitle')) {
              <p class="sec-sub">{{ str('subtitle') }}</p>
            }
            <div class="cards-grid">
              @for (item of serviceItems(); track $index) {
                <div class="info-card">
                  <h3>{{ item.title }}</h3>
                  @if (item.description) {
                    <p>{{ item.description }}</p>
                  }
                </div>
              }
            </div>
          </div>
        }

        @case ('gallery') {
          <div class="sec-container">
            <h2>{{ str('title') || 'Galería' }}</h2>
            <div class="cards-grid">
              @for (item of galleryItems(); track $index) {
                <figure class="gallery-card">
                  <img [src]="safeUrl(item.imageUrl, 'https://placehold.co/600x400')" [alt]="item.caption || 'Imagen'" />
                  @if (item.caption) {
                    <figcaption>{{ item.caption }}</figcaption>
                  }
                </figure>
              }
            </div>
          </div>
        }

        @case ('testimonials') {
          <div class="sec-container">
            <h2>{{ str('title') || 'Testimonios' }}</h2>
            <div class="cards-grid">
              @for (item of testimonialItems(); track $index) {
                <blockquote class="quote-card">
                  <p>"{{ item.quote }}"</p>
                  <footer>— {{ item.author }} @if (item.role) { <span>({{ item.role }})</span> }</footer>
                </blockquote>
              }
            </div>
          </div>
        }

        @case ('contact') {
          <div class="sec-container contact-grid">
            <div>
              <h2>{{ str('title') || 'Contacto' }}</h2>
              @if (str('address')) { <p><i class="pi pi-map-marker"></i> {{ str('address') }}</p> }
              @if (str('phone')) { <p><i class="pi pi-phone"></i> {{ str('phone') }}</p> }
              @if (str('email')) { <p><i class="pi pi-envelope"></i> {{ str('email') }}</p> }
              @if (str('hours')) { <p><i class="pi pi-clock"></i> {{ str('hours') }}</p> }
            </div>
          </div>
        }

        @case ('form') {
          <div class="sec-container form-box" id="contacto">
            <h2>{{ str('title') || 'Escríbenos' }}</h2>
            @if (str('subtitle')) {
              <p class="sec-sub">{{ str('subtitle') }}</p>
            }
            @if (submitted()) {
              <div class="form-success">¡Gracias! Recibimos tu solicitud y te contactaremos pronto.</div>
            } @else {
              <form (ngSubmit)="submitForm()" class="public-form">
                <input pInputText [(ngModel)]="leadName" name="leadName" placeholder="Tu nombre" required />
                <input pInputText [(ngModel)]="leadEmail" name="leadEmail" type="email" placeholder="tu@correo.com" required />
                <input pInputText [(ngModel)]="leadPhone" name="leadPhone" placeholder="Teléfono / WhatsApp" />
                <textarea pTextarea [(ngModel)]="leadMessage" name="leadMessage" rows="3" placeholder="¿En qué podemos ayudarte?"></textarea>
                <p-button type="submit" [label]="str('submitText') || 'Enviar mensaje'" [disabled]="previewOnly()" />
              </form>
            }
          </div>
        }

        @case ('cta') {
          <div class="sec-cta">
            <h2>{{ str('title') || '¿Listo para comenzar?' }}</h2>
            <p>{{ str('body') }}</p>
            @if (str('buttonText')) {
              <a class="btn-primary" [href]="safeUrl(str('buttonHref'), '#contacto')" [style.background]="accentColor()">
                {{ str('buttonText') }}
              </a>
            }
          </div>
        }

        @case ('whatsapp') {
          <div class="sec-cta">
            <h2>{{ str('title') || 'Conversemos por WhatsApp' }}</h2>
            <p>{{ str('body') }}</p>
            <a
              class="wa-btn"
              [href]="waHref()"
              target="_blank"
              rel="noopener noreferrer"
            >
              <i class="pi pi-whatsapp"></i>
              <span>{{ str('buttonText') || whatsappConfig()?.buttonText || 'Chatear por WhatsApp' }}</span>
            </a>
          </div>
        }

        @case ('text') {
          <div class="sec-container">
            @if (str('title')) { <h2>{{ str('title') }}</h2> }
            <p class="sec-body">{{ str('body') }}</p>
          </div>
        }

        @case ('image') {
          <div class="sec-container image-block">
            @if (str('title')) { <h2>{{ str('title') }}</h2> }
            <img
              [src]="safeUrl(str('imageUrl'), 'https://placehold.co/960x420/4F46E5/FFFFFF?text=Imagen')"
              [alt]="str('alt') || str('title') || 'Imagen de sección'"
            />
            @if (str('caption')) {
              <p class="img-caption">{{ str('caption') }}</p>
            }
          </div>
        }

        @case ('footer') {
          <footer class="sec-footer">
            <div class="footer-brand">{{ str('brand') || str('title') || 'Mi Negocio' }}</div>
            <div class="footer-meta">
              @if (str('address')) { <span>{{ str('address') }}</span> }
              @if (str('phone')) { <span>{{ str('phone') }}</span> }
              <span>{{ str('copyright') || '© 2026 Creado con Buildy Sites' }}</span>
            </div>
          </footer>
        }

        @case ('canvas') {
          <div class="sec-container sec-canvas">
            <app-canvas-renderer [props]="section().props" />
          </div>
        }
      }
    </div>
  `,
  styles: [`
    .sec-wrapper { color: #0f172a; }
    .sec-container, .sec-hero, .sec-cta, .sec-footer {
      max-width: 1000px;
      margin: 0 auto;
    }
    .sec-hero { text-align: center; }
    .hero-badge {
      display: inline-block;
      color: #fff;
      font-size: 0.78rem;
      font-weight: 700;
      padding: 0.25rem 0.75rem;
      border-radius: 999px;
      margin-bottom: 0.75rem;
    }
    .sec-hero h1 { font-size: clamp(1.75rem, 4vw, 2.75rem); margin: 0 0 0.75rem; line-height: 1.15; }
    .hero-sub { font-size: 1.05rem; color: #475569; max-width: 650px; margin: 0 auto 1.5rem; }
    .hero-actions { display: flex; justify-content: center; flex-wrap: wrap; gap: 0.75rem; }
    .btn-primary {
      display: inline-flex;
      align-items: center;
      padding: 0.7rem 1.35rem;
      border-radius: 0.5rem;
      color: #fff;
      text-decoration: none;
      font-weight: 600;
    }
    .btn-secondary {
      display: inline-flex;
      align-items: center;
      padding: 0.7rem 1.35rem;
      border-radius: 0.5rem;
      border: 1px solid #cbd5e1;
      text-decoration: none;
      font-weight: 600;
    }
    h2 { margin: 0 0 0.65rem; font-size: 1.55rem; }
    .sec-sub { color: #64748b; margin: 0 0 1.25rem; }
    .sec-body { color: #334155; line-height: 1.65; margin: 0; }
    .highlight-pill {
      display: inline-block;
      margin-top: 1rem;
      padding: 0.4rem 0.9rem;
      border-radius: 0.5rem;
      background: #e0e7ff;
      color: #3730a3;
      font-weight: 600;
      font-size: 0.875rem;
    }
    .cards-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      gap: 1rem;
      margin-top: 1rem;
    }
    .info-card, .quote-card {
      background: #fff;
      border: 1px solid #e2e8f0;
      border-radius: 0.75rem;
      padding: 1.15rem;
      margin: 0;
    }
    .info-card h3 { margin: 0 0 0.4rem; font-size: 1.05rem; }
    .info-card p { margin: 0; color: #475569; font-size: 0.9rem; }
    .gallery-card { margin: 0; border-radius: 0.75rem; overflow: hidden; border: 1px solid #e2e8f0; background: #fff; }
    .gallery-card img { width: 100%; height: 180px; object-fit: cover; display: block; }
    .gallery-card figcaption { padding: 0.6rem 0.8rem; font-size: 0.85rem; color: #475569; }
    .quote-card footer { margin-top: 0.75rem; font-size: 0.85rem; font-weight: 600; color: #475569; }
    .form-box { max-width: 560px; }
    .public-form { display: flex; flex-direction: column; gap: 0.75rem; margin-top: 1rem; }
    .form-success {
      padding: 1rem;
      border-radius: 0.5rem;
      background: #dcfce7;
      color: #166534;
      font-weight: 600;
      margin-top: 0.75rem;
    }
    .sec-cta { text-align: center; }
    .wa-btn {
      display: inline-flex;
      align-items: center;
      gap: 0.5rem;
      padding: 0.75rem 1.4rem;
      border-radius: 999px;
      background: #16a34a;
      color: #fff;
      text-decoration: none;
      font-weight: 700;
      margin-top: 0.5rem;
    }
    .image-block img { width: 100%; border-radius: 0.75rem; display: block; margin-top: 0.75rem; }
    .img-caption { font-size: 0.85rem; color: #64748b; margin-top: 0.5rem; }
    .sec-footer { color: #e2e8f0; display: flex; flex-wrap: wrap; justify-content: space-between; gap: 1rem; align-items: center; }
    .footer-brand { font-weight: 700; font-size: 1.05rem; color: #fff; }
    .footer-meta { display: flex; flex-wrap: wrap; gap: 1rem; font-size: 0.85rem; color: #94a3b8; }
  `]
})
export class SectionRendererComponent {
  readonly section = input.required<SectionDto>();
  readonly whatsappConfig = input<WhatsAppConfigDto | null>(null);
  readonly previewOnly = input(false);
  readonly formSubmitted = output<PublicFormSubmitEvent>();

  leadName = '';
  leadEmail = '';
  leadPhone = '';
  leadMessage = '';
  readonly submitted = signal(false);

  str(key: string): string {
    const val = this.section().props?.[key];
    return typeof val === 'string' ? val : '';
  }

  accentColor(): string {
    return sanitizeColor(this.str('accentColor'), '#4f46e5');
  }

  /** Section background and padding, validated like the published renderer does. */
  backgroundColor(): string {
    return sanitizeColor(this.section().styles?.backgroundColor, '#ffffff');
  }

  padding(): string {
    return sanitizeSpacing(this.section().styles?.padding, '3rem 2rem');
  }

  safeUrl(url: string | undefined, fallback = '#'): string {
    return sanitizeSafeUrl(url, fallback);
  }

  waHref(): string {
    const phone = this.str('phoneNumber') || this.whatsappConfig()?.phoneNumber || '';
    const msg = this.str('message') || this.whatsappConfig()?.defaultMessage || '';
    return buildWhatsAppLink(phone, msg);
  }

  serviceItems(): Array<{ title: string; description?: string }> {
    const raw = this.section().props?.['items'];
    if (Array.isArray(raw)) {
      return raw.map(item =>
        typeof item === 'string'
          ? { title: item }
          : { title: String((item as Record<string, unknown>)['title'] ?? ''), description: String((item as Record<string, unknown>)['description'] ?? '') }
      );
    }
    if (typeof raw === 'string') {
      return raw.split('|').filter(Boolean).map(title => ({ title: title.trim() }));
    }
    return [{ title: 'Servicio principal', description: 'Personaliza este bloque desde el editor.' }];
  }

  galleryItems(): Array<{ imageUrl: string; caption?: string }> {
    const raw = this.section().props?.['items'];
    if (Array.isArray(raw)) {
      return raw.map(item => ({
        imageUrl: String((item as Record<string, unknown>)['imageUrl'] ?? ''),
        caption: String((item as Record<string, unknown>)['caption'] ?? '')
      }));
    }
    return [
      { imageUrl: 'https://placehold.co/600x400/4F46E5/FFFFFF?text=Foto+1', caption: 'Foto 1' },
      { imageUrl: 'https://placehold.co/600x400/0EA5E9/FFFFFF?text=Foto+2', caption: 'Foto 2' }
    ];
  }

  testimonialItems(): Array<{ quote: string; author: string; role?: string }> {
    const raw = this.section().props?.['items'];
    if (Array.isArray(raw)) {
      return raw.map(item => ({
        quote: String((item as Record<string, unknown>)['quote'] ?? ''),
        author: String((item as Record<string, unknown>)['author'] ?? 'Cliente'),
        role: (item as Record<string, unknown>)['role'] ? String((item as Record<string, unknown>)['role']) : undefined
      }));
    }
    if (this.str('quote')) {
      return [{ quote: this.str('quote'), author: this.str('author') || 'Cliente' }];
    }
    return [{ quote: 'Excelente servicio y atención rápida.', author: 'Cliente satisfecho' }];
  }

  submitForm(): void {
    if (this.previewOnly() || !this.leadName.trim() || !this.leadEmail.trim()) {
      return;
    }
    this.formSubmitted.emit({
      sectionId: this.section().id,
      data: {
        nombre: this.leadName,
        email: this.leadEmail,
        telefono: this.leadPhone,
        mensaje: this.leadMessage
      }
    });
    this.submitted.set(true);
  }
}
