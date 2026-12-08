/**
 * The refresh cookie (`buildy.refresh`) is HttpOnly, SameSite=Strict and scoped to `/api/auth`
 * (docs/api/auth-flow.md). Only those requests need credentials; every other API call
 * authenticates with the Bearer header, so it must not send cookies.
 */
export function isAuthCookieRequest(url: string): boolean {
  const path = url.split(/[?#]/)[0];
  return /(^|\/)api\/auth(\/|$)/i.test(path);
}
