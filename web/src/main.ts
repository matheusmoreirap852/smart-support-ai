import { bootstrapApplication } from '@angular/platform-browser';
import type { IPublicClientApplication } from '@azure/msal-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { AppRuntimeConfig } from './app/runtime-config';

async function bootstrap(): Promise<void> {
  const response = await fetch(new URL('config.json', document.baseURI));
  if (!response.ok) {
    throw new Error(`Não foi possível carregar a configuração do site (HTTP ${response.status}).`);
  }

  const runtimeConfig = parseRuntimeConfig(await response.json());
  if (
    !runtimeConfig.paymentsApiBaseUrl.trim() &&
    (window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1')
  ) {
    runtimeConfig.paymentsApiBaseUrl = 'http://localhost:5090';
  }
  if (!runtimeConfig.apiBaseUrl?.trim()) {
    throw new Error('A URL base da API não foi definida em public/config.json.');
  }
  let msalClient: IPublicClientApplication | null = null;
  if (
    runtimeConfig.tenantId?.trim() &&
    runtimeConfig.clientId?.trim() &&
    runtimeConfig.apiScope?.trim() &&
    runtimeConfig.jobsApiScope?.trim()
  ) {
    const { BrowserCacheLocation, PublicClientApplication } = await import('@azure/msal-browser');
    const client = new PublicClientApplication({
      auth: {
        clientId: runtimeConfig.clientId,
        authority: `https://login.microsoftonline.com/${runtimeConfig.tenantId}`,
        redirectUri: new URL('.', document.baseURI).toString(),
        postLogoutRedirectUri: new URL('.', document.baseURI).toString(),
      },
      cache: { cacheLocation: BrowserCacheLocation.SessionStorage },
    });
    await client.initialize();
    const result = await client.handleRedirectPromise();
    if (result?.account) client.setActiveAccount(result.account);
    else if (!client.getActiveAccount()) client.setActiveAccount(client.getAllAccounts()[0] ?? null);
    msalClient = client;
  }

  await bootstrapApplication(App, appConfig(runtimeConfig, msalClient));
}

function parseRuntimeConfig(value: unknown): AppRuntimeConfig {
  if (typeof value !== 'object' || value === null) {
    throw new Error('A configuração do site tem formato inválido.');
  }

  const config = value as Record<string, unknown>;
  const apiBaseUrl = config['apiBaseUrl'];
  const paymentsApiBaseUrl = config['paymentsApiBaseUrl'] ?? '';
  const tenantId = config['tenantId'];
  const clientId = config['clientId'];
  const apiScope = config['apiScope'];
  const jobsApiScope = config['jobsApiScope'];
  if (
    typeof apiBaseUrl !== 'string' ||
    typeof paymentsApiBaseUrl !== 'string' ||
    typeof tenantId !== 'string' ||
    typeof clientId !== 'string' ||
    typeof apiScope !== 'string' ||
    typeof jobsApiScope !== 'string'
  ) {
    throw new Error(
      'A configuração precisa definir apiBaseUrl, paymentsApiBaseUrl, tenantId, clientId, apiScope e jobsApiScope como texto.',
    );
  }

  return { apiBaseUrl, paymentsApiBaseUrl, tenantId, clientId, apiScope, jobsApiScope };
}

void bootstrap().catch((error: unknown) => {
  console.error('Falha ao iniciar o SmartSupport:', error);
  const root = document.querySelector('app-root');
  if (root) root.textContent = 'Não foi possível iniciar o site. Verifique a configuração e tente novamente.';
});
