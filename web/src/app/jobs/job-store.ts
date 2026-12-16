import { Injectable, inject, signal } from '@angular/core';
import { ApplicationSummary, Dashboard, describeError, JobApiService, Resume } from './job-api.service';

export type JobTab = 'painel' | 'buscar' | 'candidaturas' | 'curriculos';

/** Estado compartilhado entre as telas de vagas (listas, aba ativa, candidatura aberta e avisos). */
@Injectable({ providedIn: 'root' })
export class JobStore {
  private readonly api = inject(JobApiService);

  readonly tab = signal<JobTab>('painel');
  readonly resumes = signal<Resume[]>([]);
  readonly applications = signal<ApplicationSummary[]>([]);
  readonly dashboard = signal<Dashboard | null>(null);
  readonly openApplicationId = signal<string | null>(null);
  readonly loading = signal(false);
  readonly message = signal('');
  readonly isError = signal(false);

  async refresh(): Promise<void> {
    this.loading.set(true);
    await this.run(async () => {
      const [resumes, applications, dashboard] = await Promise.all([
        this.api.listResumes(),
        this.api.listApplications(),
        this.api.dashboard(),
      ]);
      this.resumes.set(resumes);
      this.applications.set(applications);
      this.dashboard.set(dashboard);
    });
    this.loading.set(false);
  }

  open(id: string): void {
    this.openApplicationId.set(id);
  }

  info(text: string): void {
    this.isError.set(false);
    this.message.set(text);
  }

  /** Executa uma ação mostrando o erro da API de forma legível. Devolve false se falhou. */
  async run(action: () => Promise<unknown>): Promise<boolean> {
    try {
      await action();
      return true;
    } catch (error) {
      this.isError.set(true);
      this.message.set(describeError(error));
      return false;
    }
  }
}
