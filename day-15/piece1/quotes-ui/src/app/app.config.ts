import { provideHttpClient, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection,
} from '@angular/core';
import { authInterceptor } from './auth.interceptor';
import { errorInterceptor } from './error.interceptor';
import { retryInterceptor } from './retry.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    // Errors travel right to left: retryInterceptor sees the original HTTP error on every attempt,
    // and errorInterceptor maps only the final one.
    provideHttpClient(withInterceptors([errorInterceptor, authInterceptor, retryInterceptor])),
  ],
};
