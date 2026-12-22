import { InjectionToken } from '@angular/core';
import type { IPublicClientApplication } from '@azure/msal-browser';

export interface AppRuntimeConfig {
  apiBaseUrl: string;
  paymentsApiBaseUrl: string;
  tenantId: string;
  clientId: string;
  apiScope: string;
  jobsApiScope: string;
}

export const APP_RUNTIME_CONFIG = new InjectionToken<AppRuntimeConfig>('APP_RUNTIME_CONFIG');
export const MSAL_CLIENT = new InjectionToken<IPublicClientApplication | null>('MSAL_CLIENT');

export function isEntraConfigured(config: AppRuntimeConfig): boolean {
  return Boolean(
    config.tenantId.trim() &&
      config.clientId.trim() &&
      config.apiScope.trim() &&
      config.jobsApiScope.trim(),
  );
}
