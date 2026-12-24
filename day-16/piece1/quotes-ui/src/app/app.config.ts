import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { provideRouter, withViewTransitions } from '@angular/router';
import { routes } from './app.routes';
import { authInterceptor } from './auth.interceptor';
import { errorInterceptor } from './error.interceptor';
import { retryInterceptor } from './retry.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    // Animates page changes with the browser's View Transitions API; without it, pages just switch.
    provideRouter(routes, withViewTransitions()),
    // Errors travel right to left: retryInterceptor sees the original HTTP error on every attempt,
    // and errorInterceptor maps only the final one.
    provideHttpClient(withInterceptors([errorInterceptor, authInterceptor, retryInterceptor])),
  ],
};
