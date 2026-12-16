import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  ApplicationStatus,
  JobApiService,
  JobInput,
  SearchResponse,
  SearchResult,
  STATUSES,
} from './job-api.service';
import { JobStore } from './job-store';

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

      <form class="vagas-busca" (ngSubmit)="search()">
        <label>
          O que você procura
          <input name="q" [(ngModel)]="q" required placeholder="ex.: desenvolvedor .NET" />
        </label>
        <label>
          Onde
          <input name="location" [(ngModel)]="location" placeholder="ex.: São Paulo" />
        </label>
        <label class="vagas-check"><input type="checkbox" name="remote" [(ngModel)]="remote" /> Só remotas</label>
        <button type="submit" class="botao botao-principal" [disabled]="searching() || !q.trim()">
          {{ searching() ? 'Buscando...' : 'Buscar' }}
        </button>
      </form>

      @if (response(); as r) {
        <p class="vagas-meta">
          @for (s of r.sources; track s.source) {
            <span class="vagas-fonte">
              {{ s.source }}:
              @if (!s.configured) {
                desligada{{ s.source === 'Adzuna' ? ' (falta a chave gratuita)' : '' }}
              } @else if (s.error) {
                {{ s.error }}
              } @else {
                {{ s.count }} vaga(s)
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
          <p class="vagas-vazio">Nenhuma vaga encontrada. Tente termos mais gerais ou em inglês.</p>
        }
        <div class="vagas-resultados">
          @for (item of r.results; track item.job.source + item.job.externalId) {
            <article class="ticket-card">
              <div class="ticket-card-heading">
                <h4>{{ item.job.title }}</h4>
                @if (item.job.isRemote) { <span class="ticket-status">Remota</span> }
              </div>
              <p class="vagas-meta">
                <b>{{ item.job.company }}</b>
                @if (item.job.location) { · {{ item.job.location }} }
                @if (item.job.salary) { · {{ item.job.salary }} }
                @if (item.job.publishedAt) { · {{ item.job.publishedAt | date: 'dd/MM/yyyy' }} }
              </p>
              <p class="vagas-resumo">{{ preview(item.job.description) }}</p>
              <div class="vagas-acoes">
                <a class="botao botao-pequeno" [href]="item.job.url" target="_blank" rel="noopener">
                  Ver vaga (via {{ item.job.source }})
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
  protected readonly response = signal<SearchResponse | null>(null);
  protected readonly searching = signal(false);
  protected readonly saving = signal(false);
  protected readonly saved = signal(new Set<string>());
  protected readonly showManual = signal(false);
  protected q = '';
  protected location = '';
  protected remote = false;
  protected resumeId: string | null = null;
  protected manualStatus: ApplicationStatus = 'Applied';
  protected manual = emptyManual();

  protected async search(): Promise<void> {
    this.searching.set(true);
    await this.store.run(async () => {
      this.response.set(await this.api.search(this.q.trim(), this.location, this.remote));
    });
    this.searching.set(false);
  }

  protected async save(item: SearchResult, status: ApplicationStatus): Promise<void> {
    const j = item.job;
    const job: JobInput = { ...j, description: j.description };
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

function emptyManual() {
  return { title: '', company: '', location: '', url: '', salary: '', description: '', isRemote: false };
}
