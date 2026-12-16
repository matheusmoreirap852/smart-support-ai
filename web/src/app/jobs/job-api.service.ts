import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../auth.service';
import { APP_RUNTIME_CONFIG } from '../runtime-config';

export type ApplicationStatus =
  | 'Saved'
  | 'Applied'
  | 'InProcess'
  | 'Interview'
  | 'AwaitingResponse'
  | 'Offer'
  | 'Rejected'
  | 'Withdrawn';

export type JobSource = 'Manual' | 'Adzuna' | 'Remotive' | 'Arbeitnow';

export const STATUSES: { value: ApplicationStatus; label: string }[] = [
  { value: 'Saved', label: 'Salva' },
  { value: 'Applied', label: 'Candidatado' },
  { value: 'InProcess', label: 'Em processo' },
  { value: 'Interview', label: 'Entrevista' },
  { value: 'AwaitingResponse', label: 'Aguardando retorno' },
  { value: 'Offer', label: 'Oferta' },
  { value: 'Rejected', label: 'Não aprovado' },
  { value: 'Withdrawn', label: 'Desisti' },
];

export function statusLabel(status: ApplicationStatus | null | undefined): string {
  return STATUSES.find((s) => s.value === status)?.label ?? status ?? '';
}

export interface Resume {
  id: string;
  name: string;
  content: string;
  fileUrl: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface ResumeRequest {
  name: string;
  content: string;
  fileUrl: string | null;
}

export interface Job {
  id: string;
  title: string;
  company: string;
  location: string | null;
  isRemote: boolean;
  salary: string | null;
  url: string | null;
  description: string;
  source: JobSource;
  externalId: string | null;
  publishedAt: string | null;
}

export interface JobInput {
  title: string;
  company: string;
  location: string | null;
  isRemote: boolean;
  salary: string | null;
  url: string | null;
  description: string | null;
  source: JobSource;
  externalId: string | null;
  publishedAt: string | null;
}

export interface SearchResult {
  job: {
    source: JobSource;
    externalId: string;
    title: string;
    company: string;
    location: string | null;
    isRemote: boolean;
    salary: string | null;
    url: string;
    description: string;
    publishedAt: string | null;
  };
  savedJobId: string | null;
}

export interface SearchResponse {
  results: SearchResult[];
  sources: { source: JobSource; configured: boolean; count: number; error: string | null }[];
}

export interface ApplicationSummary {
  id: string;
  job: Job;
  status: ApplicationStatus;
  resumeId: string | null;
  resumeName: string | null;
  appliedAt: string | null;
  nextStep: string | null;
  nextStepAt: string | null;
  matchScore: number | null;
  createdAt: string;
  updatedAt: string;
  isStale: boolean;
}

export interface ResumeAnalysis {
  matchScore: number;
  summary: string;
  strengths: string[];
  missingKeywords: string[];
  suggestions: string[];
  mode: 'ai' | 'keywords';
}

export interface ApplicationEvent {
  id: string;
  type: 'Created' | 'StatusChanged' | 'Note' | 'Analysis';
  fromStatus: ApplicationStatus | null;
  toStatus: ApplicationStatus | null;
  note: string | null;
  occurredAt: string;
}

export interface ApplicationDetail {
  id: string;
  job: Job;
  status: ApplicationStatus;
  resume: Resume | null;
  appliedAt: string | null;
  nextStep: string | null;
  nextStepAt: string | null;
  notes: string | null;
  matchScore: number | null;
  analysis: ResumeAnalysis | null;
  analyzedAt: string | null;
  createdAt: string;
  updatedAt: string;
  history: ApplicationEvent[];
}

export interface CreateApplicationRequest {
  job: JobInput;
  status: ApplicationStatus;
  resumeId: string | null;
  appliedAt: string | null;
  notes: string | null;
}

export interface UpdateApplicationRequest {
  resumeId: string | null;
  appliedAt: string | null;
  nextStep: string | null;
  nextStepAt: string | null;
  notes: string | null;
}

export interface Dashboard {
  total: number;
  byStatus: Record<ApplicationStatus, number>;
  appliedLast7Days: number;
  appliedLast30Days: number;
  responseRate: number | null;
  interviewRate: number | null;
  averageMatchScore: number | null;
  stale: ApplicationSummary[];
  upcomingSteps: ApplicationSummary[];
  tips: string[];
}

@Injectable({ providedIn: 'root' })
export class JobApiService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly config = inject(APP_RUNTIME_CONFIG);
  private readonly base = `${this.config.apiBaseUrl.replace(/\/+$/, '')}/api/v1/jobs`;

  dashboard(): Promise<Dashboard> {
    return this.get<Dashboard>('/dashboard');
  }

  search(q: string, location: string, remote: boolean): Promise<SearchResponse> {
    let params = new HttpParams().set('q', q).set('remote', remote);
    if (location.trim()) params = params.set('location', location.trim());
    return this.get<SearchResponse>('/search', params);
  }

  listApplications(): Promise<ApplicationSummary[]> {
    return this.get<ApplicationSummary[]>('/applications');
  }

  getApplication(id: string): Promise<ApplicationDetail> {
    return this.get<ApplicationDetail>(`/applications/${encodeURIComponent(id)}`);
  }

  createApplication(body: CreateApplicationRequest): Promise<ApplicationDetail> {
    return this.send<ApplicationDetail>('POST', '/applications', body);
  }

  updateApplication(id: string, body: UpdateApplicationRequest): Promise<ApplicationDetail> {
    return this.send<ApplicationDetail>('PUT', `/applications/${encodeURIComponent(id)}`, body);
  }

  changeStatus(id: string, status: ApplicationStatus, note: string | null): Promise<ApplicationDetail> {
    return this.send<ApplicationDetail>('POST', `/applications/${encodeURIComponent(id)}/status`, {
      status,
      note,
    });
  }

  addNote(id: string, note: string): Promise<ApplicationDetail> {
    return this.send<ApplicationDetail>('POST', `/applications/${encodeURIComponent(id)}/notes`, { note });
  }

  analyze(id: string, resumeId: string | null): Promise<ApplicationDetail> {
    const query = resumeId ? `?resumeId=${encodeURIComponent(resumeId)}` : '';
    return this.send<ApplicationDetail>('POST', `/applications/${encodeURIComponent(id)}/analyze${query}`, null);
  }

  deleteApplication(id: string): Promise<void> {
    return this.send<void>('DELETE', `/applications/${encodeURIComponent(id)}`, null);
  }

  listResumes(): Promise<Resume[]> {
    return this.get<Resume[]>('/resumes');
  }

  createResume(body: ResumeRequest): Promise<Resume> {
    return this.send<Resume>('POST', '/resumes', body);
  }

  updateResume(id: string, body: ResumeRequest): Promise<Resume> {
    return this.send<Resume>('PUT', `/resumes/${encodeURIComponent(id)}`, body);
  }

  deleteResume(id: string): Promise<void> {
    return this.send<void>('DELETE', `/resumes/${encodeURIComponent(id)}`, null);
  }

  private async get<T>(path: string, params?: HttpParams): Promise<T> {
    return firstValueFrom(this.http.get<T>(this.base + path, { headers: await this.headers(), params }));
  }

  private async send<T>(method: 'POST' | 'PUT' | 'DELETE', path: string, body: unknown): Promise<T> {
    return firstValueFrom(
      this.http.request<T>(method, this.base + path, { body, headers: await this.headers() }),
    );
  }

  private async headers(): Promise<HttpHeaders> {
    return new HttpHeaders({ Authorization: `Bearer ${await this.auth.accessToken()}` });
  }
}

export function describeError(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) return 'Não foi possível conectar à API. Verifique a rede e a configuração CORS.';
    if (error.status === 401) return 'Sessão expirada. Entre novamente.';
    if (error.status === 403) return 'Sua conta não tem permissão para esta operação.';
    const detail = error.error?.detail ?? error.error?.title;
    return typeof detail === 'string' ? detail : `A API retornou HTTP ${error.status}.`;
  }
  return error instanceof Error ? error.message : 'Ocorreu um erro inesperado.';
}

/** Converte "2026-12-20T14:00" (input datetime-local) em ISO com fuso, e vice-versa. */
export function toIso(local: string): string | null {
  return local ? new Date(local).toISOString() : null;
}

export function toLocalInput(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
