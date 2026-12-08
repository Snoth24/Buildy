// Dev-server proxy for `ng serve --configuration local`: /api goes to the real API.
// The AppHost passes BUILDY_API_URL (the API's https endpoint). The API redirects http to https,
// so point it at https; the local development certificate is accepted (secure: false).
const target = process.env.BUILDY_API_URL || 'https://localhost:7050';

export default {
  '/api': {
    target,
    secure: false,
    changeOrigin: true,
    logLevel: 'warn'
  }
};
