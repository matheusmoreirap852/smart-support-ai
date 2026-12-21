import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  ApplicationStatus,
  CONTRACTS,
  JobApiService,
  JobInput,
  JobSource,
  optionLabel,
  SearchFilters,
  SearchResponse,
  SearchResult,
  SENIORITIES,
  SOURCE_INFO,
  STATUSES,
  WORKPLACES,
} from './job-api.service';
import { JobStore } from './job-store';

const FILTERS_KEY = 'vagas.filtros';

@Component({
  selector: 'app-job-search',
  imports: [DatePipe, FormsModule],
  template: `
    <section class="vagas-secao">
      <div class="vagas-titulo">
        <h2>Buscar vagas</h2>
        <button type="button" class="botao botao-pequeno" (click)="showManual.set(!showManual())">
          {{ showManual() ? 'Fechar cadastro manual' : 'Adicionar vaga por link' }}
        </button>
      </div>

      @if (showManual()) {
        <form class="ticket-form vagas-form" (ngSubmit)="saveManual()">
          <h3>Vaga de outro site (LinkedIn, Gupy, site da empresa...)</h3>
          <div class="vagas-grade">
            <label>Cargo <input name="mTitle" [(ngModel)]="manual.title" required maxlength="200" /></label>
            <label>Empresa <input name="mCompany" [(ngModel)]="manual.company" required maxlength="200" /></label>
            <label>Local <input name="mLocation" [(ngModel)]="manual.location" /></label>
            <label>Link da vaga <input name="mUrl" [(ngModel)]="manual.url" type="url" /></label>
            <label>Salário <input name="mSalary" [(ngModel)]="manual.salary" /></label>
            <label class="vagas-check"><input type="checkbox" name="mRemote" [(ngModel)]="manual.isRemote" /> Remota</label>
          </div>
          <label>
            Descrição da vaga (cole o texto: é com ele que a análise do currículo funciona)
            <textarea name="mDescription" [(ngModel)]="manual.description" rows="5"></textarea>
          </label>
          <div class="vagas-grade">
            <label>
              Status
              <select name="mStatus" [(ngModel)]="manualStatus">
                @for (s of statuses; track s.value) {
                  <option [value]="s.value">{{ s.label }}</option>
                }
              </select>
            </label>
            <label>
              Currículo enviado
              <select name="mResume" [(ngModel)]="resumeId">
                <option [ngValue]="null">Nenhum / não sei</option>
                @for (r of store.resumes(); track r.id) {
                  <option [ngValue]="r.id">{{ r.name }}</option>
                }
              </select>
            </label>
          </div>
          <button type="submit" class="botao botao-principal" [disabled]="saving()">Salvar vaga</button>
        </form>
      }

      <form class="vagas-filtros" (ngSubmit)="search()">
        <div class="vagas-busca">
          <label>
            O que você procura
            <input name="q" [(ngModel)]="f.q" required placeholder="ex.: desenvolvedor .NET" />
          </label>
          <label>
            Onde
            <input name="location" [(ngModel)]="f.location" placeholder="ex.: São Paulo" />
          </label>
          <button type="submit" class="botao botao-principal" [disabled]="searching() || !f.q.trim()">
            {{ searching() ? 'Buscando...' : 'Buscar' }}
          </button>
        </div>
        <div class="vagas-chips vagas-atalhos">
          <span class="vagas-meta">Atalhos:</span>
          @for (term of quickTerms; track term) {
            <button type="button" class="botao botao-pequeno" [disabled]="searching()" (click)="quickSearch(term)">
              {{ term }}
            </button>
          }
        </div>

        <div class="vagas-grade vagas-grade-filtros">
          <label>
            Modalidade
            <select name="workplace" [(ngModel)]="f.workplace">
              <option [ngValue]="null">Todas</option>
              @for (o of workplaces; track o.value) {
                <option [ngValue]="o.value">{{ o.label }}</option>
              }
            </select>
          </label>
          <label>
            Senioridade
            <select name="seniority" [(ngModel)]="f.seniority">
              <option [ngValue]="null">Todas</option>
              @for (o of seniorities; track o.value) {
                <option [ngValue]="o.value">{{ o.label }}</option>
              }
            </select>
          </label>
          <label>
            Contrato
            <select name="contract" [(ngModel)]="f.contract">
              <option [ngValue]="null">Todos</option>
              @for (o of contracts; track o.value) {
                <option [ngValue]="o.value">{{ o.label }}</option>
              }
            </select>
          </label>
          <label>
            Salário mínimo (R$/mês)
            <input name="minSalary" type="number" min="0" step="500" [(ngModel)]="f.minSalary" placeholder="ex.: 8000" />
          </label>
          <label>
            Publicada
            <select name="days" [(ngModel)]="f.days">
              <option [ngValue]="null">Qualquer data</option>
              <option [ngValue]="1">Últimas 24 horas</option>
              <option [ngValue]="3">Últimos 3 dias</option>
              <option [ngValue]="7">Última semana</option>
              <option [ngValue]="30">Último mês</option>
            </select>
          </label>
          <label>
            Ordenar por
            <select name="sort" [(ngModel)]="f.sort">
              <option value="Recent">Mais recentes</option>
              <option value="Salary">Maior salário</option>
              <option value="Relevance">Relevância da fonte</option>
            </select>
          </label>
        </div>

        <fieldset class="vagas-fontes">
          <legend>Fontes</legend>
          @for (s of sourceList(); track s.source) {
            <label class="vagas-check" [class.vagas-fonte-off]="!s.configured">
              <input
                type="checkbox"
                [name]="'src-' + s.source"
                [disabled]="!s.configured"
                [checked]="s.configured && isSourceOn(s.source)"
                (change)="toggleSource(s.source)"
              />
              {{ info[s.source].label }}
              <span class="vagas-meta">
                @if (s.configured) {
                  · {{ info[s.source].about }}
                } @else {
                  · falta a chave gratuita
                  @if (info[s.source].signup; as url) {
                    (<a [href]="url" target="_blank" rel="noopener">criar</a>)
                  }
                }
              </span>
            </label>
          }
        </fieldset>
        <p class="vagas-meta">
          Modalidade, senioridade e contrato são lidos do título, das etiquetas e da descrição; vagas que não informam
          ficam de fora quando o filtro está ligado. Vagas sem salário informado continuam aparecendo.
        </p>
      </form>

      @if (response(); as r) {
        <p class="vagas-meta">
          <b>{{ r.results.length }} vaga(s)</b>
          @for (s of r.sources; track s.source) {
            <span class="vagas-fonte">
              {{ info[s.source].label }}:
              @if (!s.configured) {
                desligada
              } @else if (s.error) {
                {{ s.error }}
              } @else {
                {{ s.count }}
              }
            </span>
          }
        </p>
        <div class="vagas-escolha">
          <label>
            Currículo para registrar ao clicar em "Me candidatei"
            <select name="resumeForSearch" [(ngModel)]="resumeId">
              <option [ngValue]="null">Nenhum / não sei</option>
              @for (res of store.resumes(); track res.id) {
                <option [ngValue]="res.id">{{ res.name }}</option>
              }
            </select>
          </label>
        </div>
        @if (r.results.length === 0) {
          <p class="vagas-vazio">Nenhuma vaga encontrada. Tente termos mais gerais ou tire algum filtro.</p>
        }
        <div class="vagas-resultados">
          @for (item of r.results; track item.job.source + item.job.externalId) {
            <article class="ticket-card">
              <div class="ticket-card-heading">
                <h4>{{ item.job.title }}</h4>
              </div>
              <p class="vagas-meta">
                <b>{{ item.job.company }}</b>
                @if (item.job.location) { · {{ item.job.location }} }
                @if (item.job.salary) { · {{ item.job.salary }} }
                @if (item.job.publishedAt) { · {{ item.job.publishedAt | date: 'dd/MM/yyyy' }} }
              </p>
              <div class="vagas-chips">
                @if (item.job.workplace !== 'Unknown') { <span class="chip">{{ label(workplaces, item.job.workplace) }}</span> }
                @if (item.job.seniority) { <span class="chip">{{ label(seniorities, item.job.seniority) }}</span> }
                @if (item.job.contract) { <span class="chip">{{ label(contracts, item.job.contract) }}</span> }
                @for (t of extraTags(item); track t) { <span class="chip chip-fraco">{{ t }}</span> }
              </div>
              <p class="vagas-resumo">{{ preview(item.job.description) }}</p>
              <div class="vagas-acoes">
                <a class="botao botao-pequeno" [href]="item.job.url" target="_blank" rel="noopener">
                  Ver vaga (via {{ info[item.job.source].label }})
                </a>
                @if (item.savedJobId || saved().has(key(item))) {
                  <span class="vagas-salva">Já está nas suas candidaturas</span>
                } @else {
                  <button type="button" class="botao botao-pequeno" [disabled]="saving()" (click)="save(item, 'Saved')">
                    Salvar
                  </button>
                  <button
                    type="button"
                    class="botao botao-pequeno botao-principal"
                    [disabled]="saving()"
                    (click)="save(item, 'Applied')"
                  >
                    Me candidatei
                  </button>
                }
              </div>
            </article>
          }
        </div>
      }
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobSearch {
  protected readonly store = inject(JobStore);
  private readonly api = inject(JobApiService);
  protected readonly statuses = STATUSES;
  protected readonly workplaces = WORKPLACES;
  protected readonly seniorities = SENIORITIES;
  protected readonly contracts = CONTRACTS;
  protected readonly info = SOURCE_INFO;
  protected readonly label = optionLabel;
  protected readonly response = signal<SearchResponse | null>(null);
  protected readonly searching = signal(false);
  protected readonly saving = signal(false);
  protected readonly saved = signal(new Set<string>());
  protected readonly showManual = signal(false);
  protected readonly available = signal<{ source: JobSource; configured: boolean }[]>([]);
  private readonly disabledSources = signal(new Set<JobSource>());
  protected readonly sourceList = computed(() =>
    [...this.available()].sort((a, b) => Number(b.configured) - Number(a.configured)),
  );
  protected f: SearchFilters = loadFilters();
  protected resumeId: string | null = null;
  protected manualStatus: ApplicationStatus = 'Applied';
  protected manual = emptyManual();

  constructor() {
    const stored = localStorage.getItem(`${FILTERS_KEY}.off`);
    if (stored) this.disabledSources.set(new Set(JSON.parse(stored) as JobSource[]));
    void this.store.run(async () => this.available.set(await this.api.sources()));
  }

  protected isSourceOn(source: JobSource): boolean {
    return !this.disabledSources().has(source);
  }

  protected toggleSource(source: JobSource): void {
    this.disabledSources.update((set) => {
      const next = new Set(set);
      if (next.has(source)) next.delete(source);
      else next.add(source);
      localStorage.setItem(`${FILTERS_KEY}.off`, JSON.stringify([...next]));
      return next;
    });
  }

  /** Buscas rápidas pelas tecnologias que o usuário acompanha. */
  protected readonly quickTerms = ['.NET', 'Angular', 'OutSystems', 'Python', 'Forward Deployed Engineer', 'Engenheiro de IA'];

  protected quickSearch(term: string): void {
    this.f.q = term;
    void this.search();
  }

  protected async search(): Promise<void> {
    this.searching.set(true);
    const sources = this.available()
      .filter((s) => s.configured && this.isSourceOn(s.source))
      .map((s) => s.source);
    const filters: SearchFilters = { ...this.f, sources };
    localStorage.setItem(FILTERS_KEY, JSON.stringify({ ...filters, sources: [] }));
    await this.store.run(async () => {
      this.response.set(await this.api.search(filters));
    });
    this.searching.set(false);
  }

  protected async save(item: SearchResult, status: ApplicationStatus): Promise<void> {
    const j = item.job;
    const job: JobInput = {
      title: j.title,
      company: j.company,
      location: j.location,
      isRemote: j.isRemote || j.workplace === 'Remote',
      salary: j.salary,
      url: j.url,
      description: j.description,
      source: j.source,
      externalId: j.externalId,
      publishedAt: j.publishedAt,
    };
    await this.create(job, status, () => {
      this.saved.update((s) => new Set(s).add(this.key(item)));
      this.store.info(
        status === 'Saved' ? `"${j.title}" salva para depois.` : `Candidatura em "${j.title}" registrada.`,
      );
    });
  }

  protected async saveManual(): Promise<void> {
    const m = this.manual;
    const job: JobInput = {
      title: m.title,
      company: m.company,
      location: m.location || null,
      isRemote: m.isRemote,
      salary: m.salary || null,
      url: m.url || null,
      description: m.description || null,
      source: 'Manual',
      externalId: null,
      publishedAt: null,
    };
    await this.create(job, this.manualStatus, () => {
      this.manual = emptyManual();
      this.showManual.set(false);
      this.store.info(`Vaga "${job.title}" registrada.`);
    });
  }

  protected key(item: SearchResult): string {
    return `${item.job.source}:${item.job.externalId}`;
  }

  /** Etiquetas que não repetem modalidade, senioridade e contrato (ex.: tecnologias das vagas do GitHub). */
  protected extraTags(item: SearchResult): string[] {
    const skip = /^(remot|h[ií]brid|presencial|clt|pj|j[uú]nior|pleno|s[eê]nior|est[aá]gio|especialista|verificada|formato-sugerido)/i;
    return (item.job.tags ?? []).filter((t) => !skip.test(t)).slice(0, 6);
  }

  protected preview(text: string): string {
    return text.length > 280 ? text.slice(0, 280) + '…' : text;
  }

  private async create(job: JobInput, status: ApplicationStatus, done: () => void): Promise<void> {
    this.saving.set(true);
    const ok = await this.store.run(() =>
      this.api.createApplication({ job, status, resumeId: this.resumeId, appliedAt: null, notes: null }),
    );
    if (ok) {
      done();
      void this.store.refresh();
    }
    this.saving.set(false);
  }
}

function loadFilters(): SearchFilters {
  const defaults: SearchFilters = {
    q: '',
    location: '',
    workplace: null,
    seniority: null,
    contract: null,
    minSalary: null,
    days: null,
    sort: 'Recent',
    sources: [],
  };
  try {
    const stored = localStorage.getItem(FILTERS_KEY);
    return stored ? { ...defaults, ...(JSON.parse(stored) as Partial<SearchFilters>) } : defaults;
  } catch {
    return defaults;
  }
}

function emptyManual() {
  return { title: '', company: '', location: '', url: '', salary: '', description: '', isRemote: false };
}
