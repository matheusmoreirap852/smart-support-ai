import { Injectable, inject, signal } from '@angular/core';
import type { AccountInfo, RedirectRequest } from '@azure/msal-browser';
import { APP_RUNTIME_CONFIG, isEntraConfigured, MSAL_CLIENT } from './runtime-config';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly config = inject(APP_RUNTIME_CONFIG);
  private readonly client = inject(MSAL_CLIENT);
  readonly account = signal<AccountInfo | null>(this.client?.getActiveAccount() ?? null);
  readonly configured = isEntraConfigured(this.config) && this.client !== null;

  async signIn(): Promise<void> {
    if (!this.client || !this.configured) {
      throw new Error('O login Microsoft ainda não foi configurado para este site.');
    }

    await this.client.loginRedirect(this.request);
  }

  async signOut(): Promise<void> {
    if (!this.client) return;

    await this.client.logoutRedirect({
      account: this.account(),
      postLogoutRedirectUri: this.redirectUri,
    });
  }

  async accessToken(): Promise<string> {
    if (!this.client || !this.configured) {
      throw new Error('O login Microsoft ainda não foi configurado para este site.');
    }

    const account = this.account();
    if (!account) {
      throw new Error('Entre com sua conta Microsoft para continuar.');
    }

    try {
      const result = await this.client.acquireTokenSilent({
        account,
        scopes: [this.config.apiScope, this.config.jobsApiScope],
      });
      return result.accessToken;
    } catch (error) {
      if (isInteractionRequired(error)) {
        await this.client.acquireTokenRedirect({
          ...this.request,
          account,
        });
      }
      throw error;
    }
  }

  private get request(): RedirectRequest {
    return {
      scopes: ['openid', 'profile', this.config.apiScope, this.config.jobsApiScope],
      redirectUri: this.redirectUri,
    };
  }

  private get redirectUri(): string {
    return new URL('.', document.baseURI).toString();
  }
}

function isInteractionRequired(error: unknown): boolean {
  if (typeof error !== 'object' || error === null || !('errorCode' in error)) return false;
  const code = error.errorCode;
  return code === 'interaction_required' || code === 'consent_required' || code === 'login_required';
}
