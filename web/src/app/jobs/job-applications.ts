import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApplicationStatus, ApplicationSummary, JobApiService, STATUSES } from './job-api.service';
import { JobStore } from './job-store';

@Component({
  selector: 'app-job-applications',
  imports: [DatePipe, FormsModule],
  template: `
    <section class="vagas-secao">
      <div class="vagas-titulo">
        <h2>Candidaturas</h2>
        <div class="vagas-acoes">
          <input
            class="vagas-filtro"
            type="search"
            placeholder="Filtrar por cargo ou empresa"
            aria-label="Filtrar candidaturas"
            [ngModel]="filter()"
            (ngModelChange)="filter.set($event)"
          />
          <label class="vagas-check">
            <input type="checkbox" [ngModel]="showClosed()" (ngModelChange)="showClosed.set($event)" /> Mostrar encerradas
          </label>
        </div>
      </div>

      @if (store.applications().length === 0 && !store.loading()) {
        <p class="vagas-vazio">
          Nenhuma candidatura ainda. Use "Buscar vagas" ou "Adicionar vaga por link" para registrar a primeira.
        </p>
      }

      <div class="vagas-quadro">
        @for (col of columns(); track col.status) {
          <div class="vagas-coluna">
            <h3>{{ col.label }} <span>{{ col.items.length }}</span></h3>
            @for (a of col.items; track a.id) {
              <article class="vagas-item" [class.vagas-item-parada]="a.isStale">
                <button type="button" class="vagas-item-abrir" (click)="store.open(a.id)">
                  <b>{{ a.job.title }}</b>
                  <span>{{ a.job.company }}</span>
                  <span class="vagas-meta">
                    @if (a.appliedAt) { Enviada em {{ a.appliedAt | date: 'dd/MM' }} }
                    @if (a.resumeName) { · {{ a.resumeName }} }
                    @if (a.matchScore !== null) { · {{ a.matchScore }}% }
                  </span>
                  @if (a.nextStep) {
                    <span class="vagas-proximo">
                      Próximo: {{ a.nextStep }} @if (a.nextStepAt) { ({{ a.nextStepAt | date: 'dd/MM HH:mm' }}) }
                    </span>
                  }
                  @if (a.isStale) { <span class="vagas-alerta">Sem retorno há mais de 10 dias</span> }
                </button>
                <select
                  [attr.aria-label]="'Mudar status de ' + a.job.title"
                  [ngModel]="a.status"
                  (ngModelChange)="move(a, $event)"
                >
                  @for (s of statuses; track s.value) {
                    <option [value]="s.value">{{ s.label }}</option>
                  }
                </select>
              </article>
            }
          </div>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobApplications {
  protected readonly store = inject(JobStore);
  private readonly api = inject(JobApiService);
  protected readonly statuses = STATUSES;
  protected readonly filter = signal('');
  protected readonly showClosed = signal(false);

  protected readonly columns = computed(() => {
    const term = this.filter().trim().toLowerCase();
    const closed: ApplicationStatus[] = ['Offer', 'Rejected', 'Withdrawn'];
    const items = this.store
      .applications()
      .filter((a) => !term || `${a.job.title} ${a.job.company}`.toLowerCase().includes(term));
    return STATUSES.filter((s) => this.showClosed() || !closed.includes(s.value) || s.value === 'Offer').map(
      (s) => ({ status: s.value, label: s.label, items: items.filter((a) => a.status === s.value) }),
    );
  });

  protected async move(a: ApplicationSummary, status: ApplicationStatus): Promise<void> {
    if (status === a.status) return;
    const ok = await this.store.run(() => this.api.changeStatus(a.id, status, null));
    if (ok) await this.store.refresh();
  }
}
