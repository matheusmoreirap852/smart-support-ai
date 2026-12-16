import { provideHttpClient } from '@angular/common/http';
import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
} from '@angular/core';
import type { IPublicClientApplication } from '@azure/msal-browser';
import { APP_RUNTIME_CONFIG, AppRuntimeConfig, MSAL_CLIENT } from './runtime-config';

export function appConfig(
  runtimeConfig: AppRuntimeConfig,
  msalClient: IPublicClientApplication | null,
): ApplicationConfig {
  return {
    providers: [
      provideBrowserGlobalErrorListeners(),
      provideZoneChangeDetection({ eventCoalescing: true }),
      provideHttpClient(),
      { provide: APP_RUNTIME_CONFIG, useValue: runtimeConfig },
      { provide: MSAL_CLIENT, useValue: msalClient },
    ],
  };
}
