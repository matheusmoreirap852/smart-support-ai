import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth.service';
import { APP_RUNTIME_CONFIG } from './runtime-config';

export type WorkplaceType = 'Remote' | 'Hybrid' | 'Onsite';
export type VacancyStatus = 'Open' | 'Closed';
export type ApplicationStage =
  | 'Interested'
  | 'Preparing'
  | 'Applied'
  | 'Interview'
  | 'Offer'
  | 'Rejected'
  | 'Withdrawn';

export interface JobOpportunity {
  id: string;
  company: string;
  role: string;
  description: string;
  sourceUrl: string | null;
  location: string | null;
  workplace: WorkplaceType;
  vacancyStatus: VacancyStatus;
  applicationStage: ApplicationStage;
  resumeVersion: string | null;
  notes: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface CreateJobOpportunityRequest {
  company: string;
  role: string;
  description: string;
  sourceUrl: string | null;
  location: string | null;
  workplace: WorkplaceType;
}

@Injectable({ providedIn: 'root' })
export class JobOpportunityApiService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly config = inject(APP_RUNTIME_CONFIG);
  private readonly baseUrl = this.config.apiBaseUrl.replace(/\/+$/, '');

  async list(): Promise<JobOpportunity[]> {
    const params = new HttpParams().set('page', 1).set('pageSize', 50);
    return firstValueFrom(
      this.http.get<JobOpportunity[]>(`${this.baseUrl}/api/v1/job-opportunities/`, {
        headers: await this.authorizationHeaders(),
        params,
      }),
    );
  }

  async create(request: CreateJobOpportunityRequest): Promise<JobOpportunity> {
    return firstValueFrom(
      this.http.post<JobOpportunity>(`${this.baseUrl}/api/v1/job-opportunities/`, request, {
        headers: await this.authorizationHeaders(),
      }),
    );
  }

  async updateApplication(
    id: string,
    update: { stage: ApplicationStage; resumeVersion: string | null; notes: string | null },
  ): Promise<JobOpportunity> {
    return firstValueFrom(
      this.http.patch<JobOpportunity>(
        `${this.baseUrl}/api/v1/job-opportunities/${encodeURIComponent(id)}/application`,
        update,
        { headers: await this.authorizationHeaders() },
      ),
    );
  }

  async updateVacancyStatus(id: string, status: VacancyStatus): Promise<JobOpportunity> {
    return firstValueFrom(
      this.http.patch<JobOpportunity>(
        `${this.baseUrl}/api/v1/job-opportunities/${encodeURIComponent(id)}/vacancy-status`,
        { status },
        { headers: await this.authorizationHeaders() },
      ),
    );
  }

  private async authorizationHeaders(): Promise<HttpHeaders> {
    return new HttpHeaders({ Authorization: `Bearer ${await this.auth.accessToken()}` });
  }
}
