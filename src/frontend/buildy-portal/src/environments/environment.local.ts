/**
 * Local development against the real API (`ng serve --configuration local`, used by the AppHost).
 * Same-origin `/api`: the dev server proxies it to the API (proxy.conf.mjs), so no CORS is needed
 * and the `buildy.refresh` cookie (path /api/auth) works as in production.
 */
export const environment = {
  production: false,
  apiBaseUrl: '/api',
  authApiBaseUrl: '/api/auth',
  sitesApiBaseUrl: '/api/sites',
  billingApiBaseUrl: '/api/billing',
  aiApiBaseUrl: '/api/ai',
  useMocks: false,
  mockDelay: 0,
  baseDomain: 'buildy.localhost',
  appName: 'Buildy Sites',
  version: '1.0.0'
};
