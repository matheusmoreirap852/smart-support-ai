import { Injectable, computed, inject, signal } from '@angular/core';
import { ApplicationSummary, Dashboard, describeError, JobAlert, JobApiService, Resume } from './job-api.service';

export type JobTab = 'painel' | 'novas' | 'buscar' | 'candidaturas' | 'curriculos';

/** Estado compartilhado entre as telas de vagas (listas, aba ativa, candidatura aberta e avisos). */
@Injectable({ providedIn: 'root' })
export class JobStore {
  private readonly api = inject(JobApiService);

  readonly tab = signal<JobTab>('painel');
  readonly resumes = signal<Resume[]>([]);
  readonly applications = signal<ApplicationSummary[]>([]);
  readonly dashboard = signal<Dashboard | null>(null);
  readonly alerts = signal<JobAlert[]>([]);
  /** Total de vagas novas encontradas pelas rotinas (aparece na aba "Novas vagas"). */
  readonly newMatches = computed(() => this.alerts().reduce((sum, a) => sum + a.newCount, 0));
  readonly openApplicationId = signal<string | null>(null);
  readonly loading = signal(false);
  readonly message = signal('');
  readonly isError = signal(false);

  async refresh(): Promise<void> {
    this.loading.set(true);
    await this.run(async () => {
      const [resumes, applications, dashboard, alerts] = await Promise.all([
        this.api.listResumes(),
        this.api.listApplications(),
        this.api.dashboard(),
        this.api.listAlerts(),
      ]);
      this.alerts.set(alerts);
      this.resumes.set(resumes);
      this.applications.set(applications);
      this.dashboard.set(dashboard);
    });
    this.loading.set(false);
  }

  async refreshAlerts(): Promise<void> {
    await this.run(async () => this.alerts.set(await this.api.listAlerts()));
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
