/**
 * Platform API routes (/api/platform/*, /api/platform-admin/*) use the platform operator token
 * only (features/platform-admin/core/platform-auth.interceptor.ts). The tenant token must never
 * be sent to them, and the platform token never anywhere else.
 */
const PLATFORM_PATH = /(^|\/)api\/platform(-admin)?(\/|$)/i;

export function isPlatformApiRequest(url: string): boolean {
  return PLATFORM_PATH.test(url.split(/[?#]/)[0]);
}
