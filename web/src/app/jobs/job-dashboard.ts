import { DatePipe, PercentPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { STATUSES, statusLabel } from './job-api.service';
import { JobStore } from './job-store';

@Component({
  selector: 'app-job-dashboard',
  imports: [DatePipe, PercentPipe],
  template: `
    <section class="vagas-secao">
      <div class="vagas-titulo">
        <h2>Painel</h2>
        <button type="button" class="botao botao-pequeno" [disabled]="store.loading()" (click)="store.refresh()">
          {{ store.loading() ? 'Atualizando...' : 'Atualizar' }}
        </button>
      </div>

      @if (store.dashboard(); as d) {
        <ul class="vagas-numeros">
          <li><b>{{ d.total }}</b> vagas registradas</li>
          <li><b>{{ d.appliedLast7Days }}</b> candidaturas em 7 dias</li>
          <li><b>{{ d.responseRate === null ? '–' : (d.responseRate | percent) }}</b> com resposta</li>
          <li><b>{{ d.interviewRate === null ? '–' : (d.interviewRate | percent) }}</b> chegaram à entrevista</li>
          <li><b>{{ d.averageMatchScore === null ? '–' : d.averageMatchScore + '%' }}</b> aderência média</li>
        </ul>

        <div class="vagas-funil" role="list" aria-label="Candidaturas por status">
          @for (s of statuses; track s.value) {
            <button type="button" role="listitem" class="vagas-funil-item" (click)="goTo()">
              <span>{{ s.label }}</span>
              <b>{{ d.byStatus[s.value] }}</b>
            </button>
          }
        </div>

        <div class="vagas-colunas">
          <div class="vagas-cartao">
            <h3>O que melhorar</h3>
            <ul class="vagas-dicas">
              @for (tip of d.tips; track tip) {
                <li>{{ tip }}</li>
              }
            </ul>
          </div>

          <div class="vagas-cartao">
            <h3>Próximos passos</h3>
            @if (d.upcomingSteps.length === 0) {
              <p class="vagas-vazio">Nada agendado. Registre entrevistas e prazos no detalhe da candidatura.</p>
            }
            <ul class="vagas-lista-simples">
              @for (a of d.upcomingSteps; track a.id) {
                <li>
                  <button type="button" class="vagas-link" (click)="store.open(a.id)">
                    <b>{{ a.nextStepAt | date: 'dd/MM HH:mm' }}</b> · {{ a.nextStep }} ·
                    {{ a.job.company }}
                  </button>
                </li>
              }
            </ul>
          </div>

          <div class="vagas-cartao">
            <h3>Sem retorno há mais de 10 dias</h3>
            @if (d.stale.length === 0) {
              <p class="vagas-vazio">Nenhuma candidatura parada.</p>
            }
            <ul class="vagas-lista-simples">
              @for (a of d.stale; track a.id) {
                <li>
                  <button type="button" class="vagas-link" (click)="store.open(a.id)">
                    {{ a.job.title }} · {{ a.job.company }} <span class="vagas-meta">({{ label(a.status) }})</span>
                  </button>
                </li>
              }
            </ul>
          </div>
        </div>

        @if (noResumes()) {
          <p class="ticket-message ticket-message-info">
            Comece cadastrando seu currículo na aba Currículos. Depois busque vagas ou registre as candidaturas que
            você já fez.
          </p>
        }
      } @else if (store.loading()) {
        <p class="vagas-vazio">Carregando...</p>
      }
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobDashboard {
  protected readonly store = inject(JobStore);
  protected readonly statuses = STATUSES;
  protected readonly label = statusLabel;
  protected readonly noResumes = computed(() => this.store.resumes().length === 0);

  protected goTo(): void {
    this.store.tab.set('candidaturas');
  }
}
