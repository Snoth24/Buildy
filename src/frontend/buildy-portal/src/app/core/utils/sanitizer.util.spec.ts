import {
  buildWhatsAppLink,
  MAX_MEDIA_SIZE_BYTES,
  sanitizeColor,
  sanitizePlainText,
  sanitizeSafeUrl,
  sanitizeSpacing,
  validateMediaFile
} from './sanitizer.util';

describe('sanitizer.util', () => {
  it('allows safe URLs and blocks javascript/data protocols', () => {
    expect(sanitizeSafeUrl('https://buildy.app/demo')).toBe('https://buildy.app/demo');
    expect(sanitizeSafeUrl('/contacto')).toBe('/contacto');
    expect(sanitizeSafeUrl('#servicios')).toBe('#servicios');
    expect(sanitizeSafeUrl('javascript:alert(1)')).toBe('#');
    expect(sanitizeSafeUrl('data:text/html,<script>alert(1)</script>')).toBe('#');
  });

  it('strips HTML tags and script blocks from plain text', () => {
    expect(sanitizePlainText('<b>Hola</b> <script>evil()</script> mundo')).toBe('Hola  mundo');
  });

  it('builds encoded WhatsApp click-to-chat URLs', () => {
    expect(buildWhatsAppLink('+51 999 123 456', 'Hola Buildy')).toBe(
      'https://wa.me/51999123456?text=Hola%20Buildy'
    );
  });

  it('validates allowed image formats and max file size', () => {
    expect(validateMediaFile({ type: 'image/png', size: 1024, name: 'logo.png' })).toBeNull();
    expect(validateMediaFile({ type: 'image/svg+xml', size: 1024, name: 'xss.svg' })).toContain('Formato no permitido');
    expect(validateMediaFile({ type: 'image/jpeg', size: MAX_MEDIA_SIZE_BYTES + 1, name: 'huge.jpg' })).toContain('supera el máximo');
  });
});

describe('sanitizer.util (Tarea 15B)', () => {
  it('blocks obfuscated schemes, protocol-relative and backslash URLs', () => {
    expect(sanitizeSafeUrl(' java\tscript:alert(1)')).toBe('#');
    expect(sanitizeSafeUrl('JaVaScRiPt:alert(1)')).toBe('#');
    expect(sanitizeSafeUrl('vbscript:msgbox(1)')).toBe('#');
    expect(sanitizeSafeUrl('//evil.example/phish')).toBe('#');
    expect(sanitizeSafeUrl('/\\evil.example')).toBe('#');
    expect(sanitizeSafeUrl('mailto:hola@patitas.pe')).toBe('mailto:hola@patitas.pe');
    expect(sanitizeSafeUrl('tel:+51999123456')).toBe('tel:+51999123456');
    expect(sanitizeSafeUrl('contacto')).toBe('contacto');
  });

  it('accepts hex colors and CSS lengths only', () => {
    expect(sanitizeColor('#059669', '#fff')).toBe('#059669');
    expect(sanitizeColor('red;background:url(https://evil.example/x)', '#fff')).toBe('#fff');
    expect(sanitizeColor(undefined, '#fff')).toBe('#fff');
    expect(sanitizeSpacing('3rem 2rem', '0')).toBe('3rem 2rem');
    expect(sanitizeSpacing('1px;background:url(x)', '0')).toBe('0');
  });
});
