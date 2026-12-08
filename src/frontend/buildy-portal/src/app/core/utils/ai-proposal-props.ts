/**
 * Maps a Laby AI section (title, body, string props) onto the props the builder uses for each
 * SectionType. Mirrors the backend mapper (Sites CreateWebsiteFromAiProposal / AiSectionPropsMapper)
 * so mock mode and the real API produce the same section content.
 */

import { AiPaletteProposal, AiSectionProposal } from '../models';

export function mapAiSectionProps(
  section: AiSectionProposal,
  siteName: string,
  palette?: Partial<AiPaletteProposal>
): Record<string, unknown> {
  const raw = section.props ?? {};
  const props: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(raw)) {
    if (key.trim() && key !== 'items' && key !== 'href' && value != null) {
      props[key.trim()] = value;
    }
  }

  const title = section.title ?? '';
  const body = section.body ?? '';
  const href = raw['href'];
  const items = (raw['items'] ?? '')
    .split('|')
    .map(i => i.trim())
    .filter(Boolean)
    .slice(0, 12);

  switch (section.type) {
    case 'hero':
      props['headline'] = title;
      props['subheadline'] = body;
      if ('buttonText' in props) {
        props['ctaText'] = props['buttonText'];
        delete props['buttonText'];
      }
      if (href != null) props['ctaHref'] = href;
      if (palette?.primary && !('accentColor' in props)) props['accentColor'] = palette.primary;
      break;
    case 'services':
      props['title'] = title;
      props['subtitle'] = items.length > 0 ? '' : body;
      props['items'] = items.map(i => ({ title: i, description: '' }));
      break;
    case 'form':
      props['title'] = title;
      props['subtitle'] = body;
      break;
    case 'cta':
    case 'whatsapp':
      props['title'] = title;
      props['body'] = body;
      if (href != null) props['buttonHref'] = href;
      break;
    case 'footer':
      if (!('brand' in props)) props['brand'] = title.trim() ? title : siteName;
      if (!('copyright' in props)) props['copyright'] = body;
      break;
    case 'gallery':
    case 'testimonials':
      props['title'] = title;
      props['items'] = [];
      break;
    default:
      props['title'] = title;
      if (body) props['body'] = body;
  }

  return props;
}
