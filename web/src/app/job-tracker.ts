import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from './auth.service';
import {
  ApplicationStage,
  CreateJobOpportunityRequest,
  JobOpportunity,
  JobOpportunityApiService,
  VacancyStatus,
  WorkplaceType,
} from './job-opportunity-api.service';

@Component({
  selector: 'app-job-tracker',
  imports: [DatePipe, FormsModule],
  template: `
    <div class="ticket-console">
      <div class="ticket-console-intro">
        <div>
          <p class="sobretitulo">Busca profissional · Sênior · Remoto</p>
          <h3>Vagas e candidaturas</h3>
          <p>Registre oportunidades, acompanhe cada candidatura e anote qual currículo você usou.</p>
        </div>
      </div>

      @if (message()) {
        <p class="ticket-message" [class.ticket-message-error]="isError()" role="status">{{ message() }}</p>
      }

      @if (!auth.account()) {
        <p class="ticket-message ticket-message-info" role="status">
          Entre com sua conta Microsoft na seção <a href="#tickets">Tickets</a> para acessar suas vagas.
        </p>
      } @else {
        <div class="ticket-workspace">
          <form class="ticket-form" (ngSubmit)="createOpportunity()">
            <h3>Adicionar vaga</h3>
            <label>
              Empresa
              <input name="company" [(ngModel)]="company" required maxlength="150" />
            </label>
            <label>
              Cargo
              <input name="role" [(ngModel)]="role" required maxlength="150" />
            </label>
            <label>
              Link da vaga
              <input name="sourceUrl" [(ngModel)]="sourceUrl" type="url" />
            </label>
            <label>
              Localidade
              <input name="location" [(ngModel)]="location" maxlength="150" />
            </label>
            <label>
              Formato
              <select name="workplace" [(ngModel)]="workplace">
                <option value="Remote">Remoto</option>
                <option value="Hybrid">Híbrido</option>
                <option value="Onsite">Presencial</option>
              </select>
            </label>
            <label>
              Descrição e requisitos
              <textarea name="description" [(ngModel)]="description" required rows="6"></textarea>
            </label>
            <button type="submit" class="botao botao-principal" [disabled]="saving()">
              {{ saving() ? 'Salvando...' : 'Adicionar vaga' }}
            </button>
          </form>

          <div class="ticket-list">
            <div class="ticket-list-heading">
              <h3>Minha busca</h3>
              <button type="button" class="botao" [disabled]="loading()" (click)="loadOpportunities()">
                {{ loading() ? 'Atualizando...' : 'Atualizar' }}
              </button>
            </div>

            @if (opportunities().length === 0 && !loading()) {
              <p class="ticket-empty">Nenhuma vaga registrada. Adicione uma vaga para começar a acompanhar.</p>
            }

            @for (opportunity of opportunities(); track opportunity.id) {
              <article class="ticket-card">
                <div class="ticket-card-heading">
                  <h4>{{ opportunity.role }} · {{ opportunity.company }}</h4>
                  <span class="ticket-status">{{ opportunity.vacancyStatus === 'Open' ? 'Aberta' : 'Fechada' }}</span>
                </div>
                <p>{{ opportunity.description }}</p>
                <dl>
                  <div><dt>Formato</dt><dd>{{ workplaceLabel(opportunity.workplace) }}</dd></div>
                  <div><dt>Localidade</dt><dd>{{ opportunity.location || 'Não informada' }}</dd></div>
                  <div><dt>Adicionada</dt><dd>{{ opportunity.createdAt | date: 'short' }}</dd></div>
                </dl>
                @if (opportunity.sourceUrl) {
                  <a [href]="opportunity.sourceUrl" target="_blank" rel="noopener">Abrir anúncio original</a>
                }
                <label>
                  Etapa da candidatura
                  <select
                    [ngModel]="opportunity.applicationStage"
                    (ngModelChange)="opportunity.applicationStage = $event"
                    [ngModelOptions]="{ standalone: true }"
                  >
                    @for (stage of stages; track stage.value) {
                      <option [value]="stage.value">{{ stage.label }}</option>
                    }
                  </select>
                </label>
                <label>
                  Versão do currículo usada
                  <input
                    [ngModel]="opportunity.resumeVersion ?? ''"
                    (ngModelChange)="opportunity.resumeVersion = $event || null"
                    [ngModelOptions]="{ standalone: true }"
                    maxlength="150"
                  />
                </label>
                <label>
                  Anotações
                  <textarea
                    [ngModel]="opportunity.notes ?? ''"
                    (ngModelChange)="opportunity.notes = $event || null"
                    [ngModelOptions]="{ standalone: true }"
                    rows="2"
                    maxlength="4000"
                  ></textarea>
                </label>
                <div class="job-actions">
                  <button
                    type="button"
                    class="botao"
                    [disabled]="updatingId() === opportunity.id"
                    (click)="saveApplication(opportunity)"
                  >
                    Salvar acompanhamento
                  </button>
                  <button
                    type="button"
                    class="botao"
                    [disabled]="updatingId() === opportunity.id"
                    (click)="toggleVacancyStatus(opportunity)"
                  >
                    {{ opportunity.vacancyStatus === 'Open' ? 'Marcar fechada' : 'Marcar aberta' }}
                  </button>
                </div>
              </article>
            }
          </div>
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobTracker {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(JobOpportunityApiService);
  protected readonly opportunities = signal<JobOpportunity[]>([]);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly updatingId = signal<string | null>(null);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly stages: { value: ApplicationStage; label: string }[] = [
    { value: 'Interested', label: 'Interessado' },
    { value: 'Preparing', label: 'Preparando candidatura' },
    { value: 'Applied', label: 'Candidatura enviada' },
    { value: 'Interview', label: 'Entrevista' },
    { value: 'Offer', label: 'Proposta' },
    { value: 'Rejected', label: 'Recusado' },
    { value: 'Withdrawn', label: 'Desisti' },
  ];

  protected company = '';
  protected role = '';
  protected description = '';
  protected sourceUrl = '';
  protected location = 'Remoto';
  protected workplace: WorkplaceType = 'Remote';

  constructor() {
    if (this.auth.account()) void this.loadOpportunities();
  }

  protected async createOpportunity(): Promise<void> {
    this.saving.set(true);
    const request: CreateJobOpportunityRequest = {
      company: this.company.trim(),
      role: this.role.trim(),
      description: this.description.trim(),
      sourceUrl: this.sourceUrl.trim() || null,
      location: this.location.trim() || null,
      workplace: this.workplace,
    };

    try {
      await this.api.create(request);
      this.company = '';
      this.role = '';
      this.description = '';
      this.sourceUrl = '';
      this.message.set('Vaga adicionada à sua busca.');
      this.isError.set(false);
      await this.loadOpportunities();
    } catch (error) {
      this.showError(error);
    } finally {
      this.saving.set(false);
    }
  }

  protected async loadOpportunities(): Promise<void> {
    this.loading.set(true);
    try {
      this.opportunities.set(await this.api.list());
      this.message.set('');
    } catch (error) {
      this.showError(error);
    } finally {
      this.loading.set(false);
    }
  }

  protected async saveApplication(opportunity: JobOpportunity): Promise<void> {
    this.updatingId.set(opportunity.id);
    try {
      const updated = await this.api.updateApplication(opportunity.id, {
        stage: opportunity.applicationStage,
        resumeVersion: opportunity.resumeVersion,
        notes: opportunity.notes,
      });
      this.replace(updated);
      this.message.set('Acompanhamento atualizado.');
      this.isError.set(false);
    } catch (error) {
      this.showError(error);
    } finally {
      this.updatingId.set(null);
    }
  }

  protected async toggleVacancyStatus(opportunity: JobOpportunity): Promise<void> {
    this.updatingId.set(opportunity.id);
    const status: VacancyStatus = opportunity.vacancyStatus === 'Open' ? 'Closed' : 'Open';
    try {
      this.replace(await this.api.updateVacancyStatus(opportunity.id, status));
      this.message.set('Situação da vaga atualizada.');
      this.isError.set(false);
    } catch (error) {
      this.showError(error);
    } finally {
      this.updatingId.set(null);
    }
  }

  protected workplaceLabel(workplace: WorkplaceType): string {
    return { Remote: 'Remoto', Hybrid: 'Híbrido', Onsite: 'Presencial' }[workplace];
  }

  private replace(updated: JobOpportunity): void {
    this.opportunities.update(items => items.map(item => item.id === updated.id ? updated : item));
  }

  private showError(error: unknown): void {
    this.isError.set(true);
    if (error instanceof HttpErrorResponse) {
      if (error.status === 0) {
        this.message.set('Não foi possível conectar à API. Verifique a rede e a configuração CORS.');
      } else if (error.status === 401) {
        this.message.set('Sessão expirada ou token inválido. Entre novamente.');
      } else if (error.status === 403) {
        this.message.set('Sua conta não tem permissão para acessar o módulo de vagas.');
      } else {
        this.message.set(error.error?.detail ?? `A API retornou HTTP ${error.status}.`);
      }
      return;
    }
    this.message.set(error instanceof Error ? error.message : 'Ocorreu um erro inesperado.');
  }
}
