import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AuthService } from '../auth.service';
import { ApplicationDrawer } from './application-drawer';
import { JobApplications } from './job-applications';
import { JobDashboard } from './job-dashboard';
import { JobAlerts } from './job-alerts';
import { JobSearch } from './job-search';
import { JobResumes } from './job-resumes';
import { JobStore, JobTab } from './job-store';

@Component({
  selector: 'app-job-tracker',
  imports: [JobDashboard, JobAlerts, JobSearch, JobApplications, JobResumes, ApplicationDrawer],
  template: `
    <header class="topo vagas-topo">
      <a class="marca" href="#inicio">Minhas <span>vagas</span></a>
      @if (auth.account()) {
        <nav aria-label="Seções de vagas">
          @for (t of tabs; track t.id) {
            <a
              href="#/vagas"
              [class.nav-ativo]="store.tab() === t.id"
              [attr.aria-current]="store.tab() === t.id ? 'page' : null"
              (click)="$event.preventDefault(); store.tab.set(t.id)"
              >{{ t.label }}@if (t.id === 'novas' && store.newMatches() > 0) {
                <span class="vagas-badge">{{ store.newMatches() }}</span>
              }</a
            >
          }
        </nav>
        <button type="button" class="botao botao-pequeno" (click)="auth.signOut()">Sair</button>
      } @else {
        <nav aria-label="Navegação"><a href="#inicio">Voltar ao guia</a></nav>
      }
    </header>

    <main class="vagas">
      @if (!auth.account()) {
        <section class="vagas-entrada">
          <p class="sobretitulo">Busca de emprego</p>
          <h1>Acompanhe cada candidatura em um só lugar</h1>
          <p class="lide">
            Busque vagas, registre onde você se candidatou e em que etapa está, guarde qual currículo enviou e
            receba sugestões do que melhorar. Seus dados ficam ligados à sua conta Microsoft.
          </p>
          @if (auth.configured) {
            <button type="button" class="botao botao-principal" [disabled]="signingIn()" (click)="signIn()">
              {{ signingIn() ? 'Redirecionando...' : 'Entrar com Microsoft' }}
            </button>
          } @else {
            <p class="ticket-message ticket-message-info">
              O login ainda não foi configurado. Preencha os IDs do Entra em <code>public/config.json</code>.
            </p>
          }
        </section>
      } @else {
        @if (store.message()) {
          <p class="ticket-message vagas-aviso" [class.ticket-message-error]="store.isError()" role="status">
            {{ store.message() }}
            <button type="button" class="vagas-fechar" aria-label="Fechar aviso" (click)="store.message.set('')">
              ×
            </button>
          </p>
        }
        @switch (store.tab()) {
          @case ('painel') { <app-job-dashboard /> }
          @case ('novas') { <app-job-alerts /> }
          @case ('buscar') { <app-job-search /> }
          @case ('candidaturas') { <app-job-applications /> }
          @case ('curriculos') { <app-job-resumes /> }
        }
      }
    </main>

    @if (store.openApplicationId(); as id) {
      <app-application-drawer [applicationId]="id" (closed)="store.openApplicationId.set(null)" />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobTracker {
  protected readonly auth = inject(AuthService);
  protected readonly store = inject(JobStore);
  protected readonly signingIn = signal(false);
  protected readonly tabs: { id: JobTab; label: string }[] = [
    { id: 'painel', label: 'Painel' },
    { id: 'novas', label: 'Novas vagas' },
    { id: 'buscar', label: 'Buscar vagas' },
    { id: 'candidaturas', label: 'Candidaturas' },
    { id: 'curriculos', label: 'Currículos' },
  ];

  constructor() {
    if (this.auth.account()) void this.store.refresh();
  }

  protected async signIn(): Promise<void> {
    this.signingIn.set(true);
    await this.store.run(() => this.auth.signIn());
    this.signingIn.set(false);
  }
}
