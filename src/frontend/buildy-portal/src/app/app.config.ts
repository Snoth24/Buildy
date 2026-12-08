import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners
} from '@angular/core';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import Aura from '@primeuix/themes/aura';
import { ConfirmationService, MessageService } from 'primeng/api';
import { routes } from './app.routes';
import {
  authInterceptor,
  csrfInterceptor,
  errorInterceptor,
  loadingInterceptor,
  mockInterceptor
} from './core/interceptors';
import { AuthService } from './core/auth/auth.service';
import { platformAuthInterceptor } from './features/platform-admin/core/platform-auth.interceptor';
import { environment } from '../environments/environment';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideHttpClient(
      withFetch(),
      withInterceptors([
        platformAuthInterceptor,
        authInterceptor,
        csrfInterceptor,
        errorInterceptor,
        loadingInterceptor,
        ...(environment.useMocks ? [mockInterceptor] : [])
      ])
    ),
    provideRouter(routes, withComponentInputBinding()),
    providePrimeNG({
      theme: {
        preset: Aura,
        options: {
          darkModeSelector: '.app-dark'
        }
      }
    }),
    MessageService,
    ConfirmationService,
    provideAppInitializer(() => inject(AuthService).initAuth())
  ]
};
