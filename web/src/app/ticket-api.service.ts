import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth.service';
import { APP_RUNTIME_CONFIG } from './runtime-config';

export interface Ticket {
  id: string;
  title: string;
  description: string;
  customerEmail: string;
  status: string;
  priority: string;
  category: string;
  triageConfidence: number | null;
  requiresHumanReview: boolean;
  suggestedResponse: string | null;
  resolution: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface CreateTicketRequest {
  title: string;
  description: string;
  customerEmail: string;
}

@Injectable({ providedIn: 'root' })
export class TicketApiService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly config = inject(APP_RUNTIME_CONFIG);
  private readonly baseUrl = this.config.apiBaseUrl.replace(/\/+$/, '');

  async listTickets(): Promise<Ticket[]> {
    const params = new HttpParams().set('page', 1).set('pageSize', 50);
    return firstValueFrom(
      this.http.get<Ticket[]>(`${this.baseUrl}/api/v1/tickets/`, {
        headers: await this.authorizationHeaders(),
        params,
      }),
    );
  }

  async createTicket(request: CreateTicketRequest): Promise<Ticket> {
    return firstValueFrom(
      this.http.post<Ticket>(`${this.baseUrl}/api/v1/tickets/`, request, {
        headers: await this.authorizationHeaders(),
      }),
    );
  }

  async getTicket(id: string): Promise<Ticket> {
    return firstValueFrom(
      this.http.get<Ticket>(`${this.baseUrl}/api/v1/tickets/${encodeURIComponent(id)}`, {
        headers: await this.authorizationHeaders(),
      }),
    );
  }

  private async authorizationHeaders(): Promise<HttpHeaders> {
    return new HttpHeaders({ Authorization: `Bearer ${await this.auth.accessToken()}` });
  }
}
