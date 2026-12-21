import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  ApplicationStatus,
  CONTRACTS,
  ContractType,
  JobAlert,
  JobAlertMatch,
  JobAlertRequest,
  JobApiService,
  optionLabel,
  SENIORITIES,
  Seniority,
  SOURCE_INFO,
  Workplace,
  WORKPLACES,
} from './job-api.service';
import { JobStore } from './job-store';

interface AlertForm {
  name: string;
  keywords: string;
  location: string;
  workplace: Workplace | null;
  seniority: Seniority | null;
  contract: ContractType | null;
  minSalary: number | null;
}

/** Rotinas (buscas salvas que rodam todo dia às 8h) e as vagas novas que elas encontraram. */
@Component({
  selector: 'app-job-alerts',
  imports: [DatePipe, FormsModule],
  template: `
    <section class="vagas-secao">
      <div class="vagas-titulo">
        <h2>Novas vagas</h2>
        <div class="vagas-acoes">
          <label class="vagas-check">
            <input type="checkbox" name="onlyNew" [ngModel]="onlyNew()" (ngModelChange)="onlyNew.set($event)" /> Só as
            não vistas
          </label>
          @if (newCount() > 0) {
            <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="markAllSeen()">
              Marcar todas como vistas
            </button>
          }
        </div>
      </div>
      <p class="vagas-meta">
        Suas rotinas buscam vagas sozinhas todo dia às 8h (horário de Brasília). Aqui aparecem só as vagas que ainda não
        tinham aparecido antes: a mesma vaga em outra fonte não se repete, e o que já está nas candidaturas fica de fora.
      </p>

      @if (store.alerts().length === 0 && loaded()) {
        <div class="ticket-card vagas-rotina-vazia">
          <h3>Comece com as rotinas sugeridas</h3>
          <p>
            Cria buscas diárias de .NET, Angular, Forward Deployed Engineer, OutSystems, Python e Engenheiro de IA, no Brasil e
            remotas, e já roda a primeira agora com as vagas dos últimos 30 dias.
          </p>
          <button type="button" class="botao botao-principal" [disabled]="busy()" (click)="createPresets()">
            {{ busy() ? 'Buscando vagas...' : 'Criar rotinas sugeridas' }}
          </button>
        </div>
      } @else if (loaded()) {
        <p class="vagas-meta">
          <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="createPresets()">
            {{ busy() ? 'Buscando vagas...' : 'Adicionar as rotinas sugeridas que faltam' }}
          </button>
          (.NET, Angular, Forward Deployed Engineer, OutSystems, Python e Engenheiro de IA)
        </p>
      }

      @if (matches().length > 0) {
        <div class="vagas-escolha">
          <label>
            Currículo para registrar ao clicar em "Me candidatei"
            <select name="resumeForAlerts" [(ngModel)]="resumeId">
              <option [ngValue]="null">Nenhum / não sei</option>
              @for (res of store.resumes(); track res.id) {
                <option [ngValue]="res.id">{{ res.name }}</option>
              }
            </select>
          </label>
        </div>
      }

      @if (loaded() && store.alerts().length > 0 && visible().length === 0) {
        <p class="vagas-vazio">
          Nenhuma vaga nova por enquanto. A próxima busca automática é
          {{ nextRun() ? (nextRun() | date: "dd/MM 'às' HH:mm") : 'amanhã às 8h' }}; você também pode rodar as rotinas
          agora.
        </p>
      }

      <div class="vagas-resultados">
        @for (m of visible(); track m.id) {
          <article class="ticket-card" [class.vagas-nova]="m.status === 'New'">
            <div class="ticket-card-heading">
              <h4>{{ m.title }}</h4>
              @if (m.status === 'New') {
                <span class="chip chip-nova">nova</span>
              }
            </div>
            <p class="vagas-meta">
              <b>{{ m.company }}</b>
              @if (m.location) { · {{ m.location }} }
              @if (m.salary) { · {{ m.salary }} }
              @if (m.publishedAt) { · publicada {{ m.publishedAt | date: 'dd/MM' }} }
              · {{ alertName(m.alertId) }}
            </p>
            <div class="vagas-chips">
              @if (m.workplace !== 'Unknown') { <span class="chip">{{ label(workplaces, m.workplace) }}</span> }
              @if (m.seniority) { <span class="chip">{{ label(seniorities, m.seniority) }}</span> }
              @if (m.contract) { <span class="chip">{{ label(contracts, m.contract) }}</span> }
            </div>
            <p class="vagas-resumo">{{ preview(m.description) }}</p>
            <div class="vagas-acoes">
              <a class="botao botao-pequeno" [href]="m.url" target="_blank" rel="noopener" (click)="seen(m)">
                Ver vaga (via {{ info[m.source].label }})
              </a>
              @if (m.status === 'Saved') {
                <span class="vagas-salva">Já está nas suas candidaturas</span>
              } @else {
                <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="save(m, 'Saved')">
                  Salvar
                </button>
                <button
                  type="button"
                  class="botao botao-pequeno botao-principal"
                  [disabled]="busy()"
                  (click)="save(m, 'Applied')"
                >
                  Me candidatei
                </button>
                <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="dismiss(m)">
                  Descartar
                </button>
              }
            </div>
          </article>
        }
      </div>

      @if (store.alerts().length > 0) {
        <div class="vagas-titulo">
          <h3>Rotinas</h3>
          <button type="button" class="botao botao-pequeno" (click)="showForm.set(!showForm())">
            {{ showForm() ? 'Fechar' : 'Nova rotina' }}
          </button>
        </div>
      }

      @if (showForm()) {
        <form class="ticket-form vagas-form" (ngSubmit)="createAlert()">
          <div class="vagas-grade">
            <label>O que buscar <input name="aKeywords" [(ngModel)]="form.keywords" required placeholder="ex.: React" /></label>
            <label>Nome (opcional) <input name="aName" [(ngModel)]="form.name" maxlength="120" /></label>
            <label>Onde <input name="aLocation" [(ngModel)]="form.location" placeholder="ex.: São Paulo" /></label>
            <label>
              Modalidade
              <select name="aWorkplace" [(ngModel)]="form.workplace">
                <option [ngValue]="null">Todas</option>
                @for (o of workplaces; track o.value) { <option [ngValue]="o.value">{{ o.label }}</option> }
              </select>
            </label>
            <label>
              Senioridade
              <select name="aSeniority" [(ngModel)]="form.seniority">
                <option [ngValue]="null">Todas</option>
                @for (o of seniorities; track o.value) { <option [ngValue]="o.value">{{ o.label }}</option> }
              </select>
            </label>
            <label>
              Contrato
              <select name="aContract" [(ngModel)]="form.contract">
                <option [ngValue]="null">Todos</option>
                @for (o of contracts; track o.value) { <option [ngValue]="o.value">{{ o.label }}</option> }
              </select>
            </label>
            <label>
              Salário mínimo (R$/mês)
              <input name="aMinSalary" type="number" min="0" step="500" [(ngModel)]="form.minSalary" />
            </label>
          </div>
          <button type="submit" class="botao botao-principal" [disabled]="busy() || !form.keywords.trim()">
            Criar e rodar agora
          </button>
        </form>
      }

      <div class="vagas-rotinas">
        @for (a of store.alerts(); track a.id) {
          <article class="ticket-card" [class.vagas-rotina-off]="!a.enabled">
            <div class="ticket-card-heading">
              <h4>{{ a.name }}</h4>
              @if (a.newCount > 0) { <span class="chip chip-nova">{{ a.newCount }} nova(s)</span> }
            </div>
            <p class="vagas-meta">
              Busca "{{ a.keywords }}"{{ describe(a) }}.
              @if (a.lastRunAt) {
                Última busca {{ a.lastRunAt | date: "dd/MM 'às' HH:mm" }} ({{ a.lastRunNew }} nova(s)).
              } @else {
                Ainda não rodou.
              }
              @if (a.enabled && a.nextRunAt) {
                Próxima: {{ a.nextRunAt | date: "dd/MM 'às' HH:mm" }}.
              } @else if (!a.enabled) {
                Desligada.
              }
            </p>
            @if (a.lastRunError) { <p class="vagas-meta">{{ a.lastRunError }}</p> }
            <div class="vagas-acoes">
              <button type="button" class="botao botao-pequeno botao-principal" [disabled]="busy()" (click)="run(a)">
                {{ running() === a.id ? 'Buscando...' : 'Rodar agora' }}
              </button>
              <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="toggle(a)">
                {{ a.enabled ? 'Desligar' : 'Ligar' }}
              </button>
              <button type="button" class="botao botao-pequeno" [disabled]="busy()" (click)="remove(a)">Excluir</button>
            </div>
          </article>
        }
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobAlerts {
  protected readonly store = inject(JobStore);
  private readonly api = inject(JobApiService);
  protected readonly workplaces = WORKPLACES;
  protected readonly seniorities = SENIORITIES;
  protected readonly contracts = CONTRACTS;
  protected readonly info = SOURCE_INFO;
  protected readonly label = optionLabel;
  protected readonly matches = signal<JobAlertMatch[]>([]);
  protected readonly onlyNew = signal(false);
  protected readonly loaded = signal(false);
  protected readonly busy = signal(false);
  protected readonly running = signal<string | null>(null);
  protected readonly showForm = signal(false);
  protected readonly visible = computed(() =>
    this.onlyNew() ? this.matches().filter((m) => m.status === 'New') : this.matches(),
  );
  protected readonly newCount = computed(() => this.matches().filter((m) => m.status === 'New').length);
  protected readonly nextRun = computed(() => this.store.alerts().find((a) => a.nextRunAt)?.nextRunAt ?? null);
  protected resumeId: string | null = null;
  protected form: AlertForm = emptyForm();

  constructor() {
    void this.load();
  }

  protected alertName(id: string): string {
    return this.store.alerts().find((a) => a.id === id)?.name ?? 'Rotina';
  }

  protected describe(a: JobAlert): string {
    const parts = [
      a.location ? `em ${a.location}` : '',
      a.workplace ? optionLabel(WORKPLACES, a.workplace).toLowerCase() : '',
      a.seniority ? optionLabel(SENIORITIES, a.seniority) : '',
      a.contract ? optionLabel(CONTRACTS, a.contract) : '',
      a.minSalary ? `a partir de R$ ${a.minSalary}` : '',
    ].filter(Boolean);
    return parts.length ? `, ${parts.join(', ')}` : '';
  }

  protected preview(text: string): string {
    return text.length > 240 ? text.slice(0, 240) + '…' : text;
  }

  protected async createPresets(): Promise<void> {
    await this.busyWhile(async () => {
      const created = await this.api.createPresetAlerts();
      if (created.length === 0) {
        this.store.info('Você já tem todas as rotinas sugeridas.');
        return;
      }
      let found = 0;
      for (const alert of created) found += (await this.api.runAlert(alert.id)).newMatches;
      this.store.info(`${created.length} rotina(s) criada(s). A primeira busca trouxe ${found} vaga(s).`);
    });
  }

  protected async createAlert(): Promise<void> {
    const f = this.form;
    const body: JobAlertRequest = {
      name: f.name.trim() || null,
      keywords: f.keywords.trim(),
      location: f.location.trim() || null,
      workplace: f.workplace,
      seniority: f.seniority,
      contract: f.contract,
      minSalary: f.minSalary || null,
      sources: null,
      enabled: true,
    };
    await this.busyWhile(async () => {
      const alert = await this.api.createAlert(body);
      const run = await this.api.runAlert(alert.id);
      this.form = emptyForm();
      this.showForm.set(false);
      this.store.info(`Rotina "${alert.name}" criada: ${run.newMatches} vaga(s) nova(s).`);
    });
  }

  protected async run(a: JobAlert): Promise<void> {
    this.running.set(a.id);
    await this.busyWhile(async () => {
      const result = await this.api.runAlert(a.id);
      this.store.info(
        result.newMatches > 0
          ? `"${a.name}": ${result.newMatches} vaga(s) nova(s).`
          : `"${a.name}": nenhuma vaga nova (${result.found} encontrada(s), todas já tinham aparecido).`,
      );
    });
    this.running.set(null);
  }

  protected async toggle(a: JobAlert): Promise<void> {
    await this.busyWhile(() =>
      this.api.updateAlert(a.id, {
        name: a.name,
        keywords: a.keywords,
        location: a.location,
        workplace: a.workplace,
        seniority: a.seniority,
        contract: a.contract,
        minSalary: a.minSalary,
        sources: a.sources,
        enabled: !a.enabled,
      }),
    );
  }

  protected async remove(a: JobAlert): Promise<void> {
    if (!confirm(`Excluir a rotina "${a.name}" e as vagas que ela encontrou?`)) return;
    await this.busyWhile(() => this.api.deleteAlert(a.id));
  }

  protected async seen(m: JobAlertMatch): Promise<void> {
    if (m.status !== 'New') return;
    await this.store.run(async () => this.replace(await this.api.setMatchStatus(m.id, 'Seen')));
    void this.store.refreshAlerts();
  }

  protected async dismiss(m: JobAlertMatch): Promise<void> {
    const ok = await this.store.run(() => this.api.setMatchStatus(m.id, 'Dismissed'));
    if (ok) {
      this.matches.update((list) => list.filter((x) => x.id !== m.id));
      void this.store.refreshAlerts();
    }
  }

  protected async save(m: JobAlertMatch, status: ApplicationStatus): Promise<void> {
    await this.busyWhile(async () => {
      await this.api.createApplication({
        job: {
          title: m.title,
          company: m.company,
          location: m.location,
          isRemote: m.isRemote || m.workplace === 'Remote',
          salary: m.salary,
          url: m.url,
          description: m.description,
          source: m.source,
          externalId: m.externalId,
          publishedAt: m.publishedAt,
        },
        status,
        resumeId: this.resumeId,
        appliedAt: null,
        notes: null,
      });
      await this.api.setMatchStatus(m.id, 'Saved');
      this.store.info(status === 'Saved' ? `"${m.title}" salva para depois.` : `Candidatura em "${m.title}" registrada.`);
    });
  }

  protected async markAllSeen(): Promise<void> {
    await this.busyWhile(() => this.api.markAllMatchesSeen());
  }

  private replace(updated: JobAlertMatch): void {
    this.matches.update((list) => list.map((x) => (x.id === updated.id ? updated : x)));
  }

  private async load(): Promise<void> {
    await this.store.run(async () => {
      const [alerts, matches] = await Promise.all([this.api.listAlerts(), this.api.listMatches()]);
      this.store.alerts.set(alerts);
      this.matches.set(matches);
    });
    this.loaded.set(true);
  }

  /** Executa a ação, recarrega rotinas, vagas e candidaturas. */
  private async busyWhile(action: () => Promise<unknown>): Promise<void> {
    this.busy.set(true);
    const ok = await this.store.run(action);
    if (ok) {
      await this.load();
      void this.store.refresh();
    }
    this.busy.set(false);
  }
}

function emptyForm(): AlertForm {
  return { name: '', keywords: '', location: '', workplace: null, seniority: null, contract: null, minSalary: null };
}
