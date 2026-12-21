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

export type JobSource =
  | 'Manual'
  | 'Adzuna'
  | 'Remotive'
  | 'Arbeitnow'
  | 'GitHub'
  | 'Jooble'
  | 'Careerjet'
  | 'JSearch';

export type Workplace = 'Unknown' | 'Remote' | 'Hybrid' | 'Onsite';
export type Seniority = 'Intern' | 'Junior' | 'Mid' | 'Senior' | 'Lead';
export type ContractType = 'Clt' | 'Pj' | 'Internship' | 'Temporary';
export type SearchSort = 'Recent' | 'Salary' | 'Relevance';

export const WORKPLACES: { value: Workplace; label: string }[] = [
  { value: 'Remote', label: 'Remoto' },
  { value: 'Hybrid', label: 'Híbrido' },
  { value: 'Onsite', label: 'Presencial' },
];

export const SENIORITIES: { value: Seniority; label: string }[] = [
  { value: 'Intern', label: 'Estágio' },
  { value: 'Junior', label: 'Júnior' },
  { value: 'Mid', label: 'Pleno' },
  { value: 'Senior', label: 'Sênior' },
  { value: 'Lead', label: 'Liderança/Especialista' },
];

export const CONTRACTS: { value: ContractType; label: string }[] = [
  { value: 'Clt', label: 'CLT' },
  { value: 'Pj', label: 'PJ' },
  { value: 'Internship', label: 'Estágio' },
  { value: 'Temporary', label: 'Temporário/Freela' },
];

/** Descrição das fontes para a tela: o que cada uma traz e onde criar a chave, quando precisa. */
export const SOURCE_INFO: Record<JobSource, { label: string; about: string; signup?: string }> = {
  Manual: { label: 'Manual', about: 'Cadastrada por você' },
  GitHub: { label: 'GitHub (comunidade)', about: 'backend-br, frontendbr, react-brasil, soujava e outros' },
  Adzuna: { label: 'Adzuna', about: 'Agregador com vagas do Brasil', signup: 'https://developer.adzuna.com/' },
  Jooble: { label: 'Jooble', about: 'Agregador com vagas do Brasil', signup: 'https://br.jooble.org/api/about' },
  Careerjet: { label: 'Careerjet', about: 'Buscador com edição brasileira', signup: 'https://www.careerjet.com.br/partners/api' },
  JSearch: { label: 'JSearch (Google Jobs)', about: 'LinkedIn, Gupy, Indeed e sites de empresas', signup: 'https://rapidapi.com/letscrape-6bRBa3QguO5/api/jsearch' },
  Remotive: { label: 'Remotive', about: 'Remotas de empresas de fora que aceitam o Brasil' },
  Arbeitnow: { label: 'Arbeitnow', about: 'Vagas da Europa; só com "Incluir vagas do exterior"' },
};

export function optionLabel<T extends string>(options: { value: T; label: string }[], value: T | null | undefined): string {
  return options.find((o) => o.value === value)?.label ?? '';
}

export interface SearchFilters {
  q: string;
  location: string;
  workplace: Workplace | null;
  seniority: Seniority | null;
  contract: ContractType | null;
  minSalary: number | null;
  days: number | null;
  sort: SearchSort;
  sources: JobSource[];
  /** Incluir vagas que não aceitam quem mora no Brasil (EUA, Europa...). */
  international: boolean;
}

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
    workplace: Workplace;
    seniority: Seniority | null;
    contract: ContractType | null;
    salaryMin: number | null;
    tags: string[] | null;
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

export type AlertMatchStatus = 'New' | 'Seen' | 'Saved' | 'Dismissed';

/** Rotina: busca salva que roda sozinha todo dia e guarda as vagas que ainda não tinham aparecido. */
export interface JobAlert {
  id: string;
  name: string;
  keywords: string;
  location: string | null;
  workplace: Workplace | null;
  seniority: Seniority | null;
  contract: ContractType | null;
  minSalary: number | null;
  sources: JobSource[];
  enabled: boolean;
  createdAt: string;
  lastRunAt: string | null;
  lastRunNew: number;
  lastRunError: string | null;
  newCount: number;
  nextRunAt: string | null;
}

export interface JobAlertRequest {
  name: string | null;
  keywords: string;
  location: string | null;
  workplace: Workplace | null;
  seniority: Seniority | null;
  contract: ContractType | null;
  minSalary: number | null;
  sources: JobSource[] | null;
  enabled: boolean;
}

export interface JobAlertMatch {
  id: string;
  alertId: string;
  source: JobSource;
  externalId: string;
  title: string;
  company: string;
  location: string | null;
  isRemote: boolean;
  workplace: Workplace;
  seniority: Seniority | null;
  contract: ContractType | null;
  salary: string | null;
  url: string;
  description: string;
  publishedAt: string | null;
  foundAt: string;
  status: AlertMatchStatus;
}

export interface JobAlertRun {
  alertId: string;
  newMatches: number;
  found: number;
  error: string | null;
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

  search(f: SearchFilters): Promise<SearchResponse> {
    let params = new HttpParams().set('q', f.q.trim()).set('sort', f.sort);
    if (f.location.trim()) params = params.set('location', f.location.trim());
    if (f.workplace) params = params.set('workplace', f.workplace);
    if (f.seniority) params = params.set('seniority', f.seniority);
    if (f.contract) params = params.set('contract', f.contract);
    if (f.minSalary) params = params.set('minSalary', f.minSalary);
    if (f.days) params = params.set('days', f.days);
    if (f.sources.length) params = params.set('sources', f.sources.join(','));
    if (f.international) params = params.set('international', true);
    return this.get<SearchResponse>('/search', params);
  }

  sources(): Promise<{ source: JobSource; configured: boolean }[]> {
    return this.get<{ source: JobSource; configured: boolean }[]>('/sources');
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

  listAlerts(): Promise<JobAlert[]> {
    return this.get<JobAlert[]>('/alerts');
  }

  createAlert(body: JobAlertRequest): Promise<JobAlert> {
    return this.send<JobAlert>('POST', '/alerts', body);
  }

  createPresetAlerts(): Promise<JobAlert[]> {
    return this.send<JobAlert[]>('POST', '/alerts/presets', null);
  }

  updateAlert(id: string, body: JobAlertRequest): Promise<JobAlert> {
    return this.send<JobAlert>('PUT', `/alerts/${encodeURIComponent(id)}`, body);
  }

  deleteAlert(id: string): Promise<void> {
    return this.send<void>('DELETE', `/alerts/${encodeURIComponent(id)}`, null);
  }

  runAlert(id: string): Promise<JobAlertRun> {
    return this.send<JobAlertRun>('POST', `/alerts/${encodeURIComponent(id)}/run`, null);
  }

  listMatches(status: AlertMatchStatus | null = null): Promise<JobAlertMatch[]> {
    const params = status ? new HttpParams().set('status', status) : undefined;
    return this.get<JobAlertMatch[]>('/alerts/matches', params);
  }

  setMatchStatus(id: string, status: AlertMatchStatus): Promise<JobAlertMatch> {
    return this.send<JobAlertMatch>('POST', `/alerts/matches/${encodeURIComponent(id)}/status`, { status });
  }

  markAllMatchesSeen(): Promise<{ updated: number }> {
    return this.send<{ updated: number }>('POST', '/alerts/matches/seen', null);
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
