import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  ApplicationDetail,
  ApplicationEvent,
  ApplicationStatus,
  JobApiService,
  STATUSES,
  statusLabel,
  toIso,
  toLocalInput,
} from './job-api.service';
import { JobStore } from './job-store';

@Component({
  selector: 'app-application-drawer',
  imports: [DatePipe, FormsModule],
  host: { '(document:keydown.escape)': 'closed.emit()' },
  template: `
    <div class="vagas-fundo" (click)="closed.emit()"></div>
    <aside class="vagas-gaveta" role="dialog" aria-modal="true" aria-labelledby="gaveta-titulo">
      @if (detail(); as d) {
        <div class="vagas-titulo">
          <div>
            <p class="sobretitulo">{{ d.job.company }} · via {{ d.job.source }}</p>
            <h2 id="gaveta-titulo">{{ d.job.title }}</h2>
          </div>
          <button type="button" class="botao botao-pequeno" (click)="closed.emit()">Fechar</button>
        </div>
        <p class="vagas-meta">
          @if (d.job.location) { {{ d.job.location }} · }
          {{ d.job.isRemote ? 'Remota' : 'Presencial/híbrida' }}
          @if (d.job.salary) { · {{ d.job.salary }} }
          @if (d.job.url) { · <a [href]="d.job.url" target="_blank" rel="noopener">Abrir vaga</a> }
        </p>

        <form class="vagas-status" (ngSubmit)="changeStatus()">
          <label>
            Status
            <select name="status" [(ngModel)]="status">
              @for (s of statuses; track s.value) {
                <option [value]="s.value">{{ s.label }}</option>
              }
            </select>
          </label>
          <label>
            Comentário (opcional)
            <input name="statusNote" [(ngModel)]="statusNote" placeholder="ex.: recrutadora respondeu por e-mail" />
          </label>
          <button type="submit" class="botao botao-principal botao-pequeno" [disabled]="busy()">Atualizar status</button>
        </form>

        <form class="ticket-form vagas-form" (ngSubmit)="save()">
          <div class="vagas-grade">
            <label>
              Currículo enviado
              <select name="resume" [(ngModel)]="resumeId">
                <option [ngValue]="null">Nenhum / não sei</option>
                @for (r of store.resumes(); track r.id) {
                  <option [ngValue]="r.id">{{ r.name }}</option>
                }
              </select>
            </label>
            <label>Data da candidatura <input name="appliedAt" type="datetime-local" [(ngModel)]="appliedAt" /></label>
            <label>Próximo passo <input name="nextStep" [(ngModel)]="nextStep" placeholder="ex.: entrevista técnica" /></label>
            <label>Quando <input name="nextStepAt" type="datetime-local" [(ngModel)]="nextStepAt" /></label>
          </div>
          <label>Anotações <textarea name="notes" rows="3" [(ngModel)]="notes"></textarea></label>
          @if (d.resume?.fileUrl) {
            <a class="vagas-link" [href]="d.resume!.fileUrl" target="_blank" rel="noopener">Abrir o currículo enviado</a>
          }
          <button type="submit" class="botao botao-pequeno" [disabled]="busy()">Salvar dados</button>
        </form>

        <div class="vagas-cartao">
          <div class="vagas-titulo">
            <h3>O que melhorar para esta vaga</h3>
            <button type="button" class="botao botao-pequeno botao-principal" [disabled]="busy()" (click)="analyze()">
              {{ busy() ? 'Analisando...' : d.analysis ? 'Analisar de novo' : 'Analisar currículo' }}
            </button>
          </div>
          @if (d.analysis; as a) {
            <p class="vagas-aderencia"><b>{{ a.matchScore }}%</b> de aderência · {{ a.summary }}</p>
            @if (a.strengths.length) {
              <p><b>Pontos fortes:</b> {{ a.strengths.join(', ') }}</p>
            }
            @if (a.missingKeywords.length) {
              <p><b>Faltam no currículo:</b> {{ a.missingKeywords.join(', ') }}</p>
            }
            <ul class="vagas-dicas">
              @for (s of a.suggestions; track s) {
                <li>{{ s }}</li>
              }
            </ul>
            <p class="vagas-meta">
              {{ a.mode === 'ai' ? 'Análise feita por IA (Azure OpenAI)' : 'Análise por palavras-chave (IA não configurada)' }}
              @if (d.analyzedAt) { · {{ d.analyzedAt | date: 'dd/MM/yyyy HH:mm' }} }
            </p>
          } @else {
            <p class="vagas-vazio">
              Compara o currículo enviado com a descrição da vaga e sugere ajustes. Escolha o currículo acima antes.
            </p>
          }
        </div>

        <div class="vagas-cartao">
          <h3>Histórico</h3>
          <form class="vagas-status" (ngSubmit)="addNote()">
            <label>
              Nova anotação
              <input name="newNote" [(ngModel)]="newNote" placeholder="ex.: perguntaram sobre SOLID e filas" />
            </label>
            <button type="submit" class="botao botao-pequeno" [disabled]="busy() || !newNote.trim()">Adicionar</button>
          </form>
          <ol class="vagas-historico">
            @for (e of d.history; track e.id) {
              <li>
                <span class="vagas-meta">{{ e.occurredAt | date: 'dd/MM/yyyy HH:mm' }}</span>
                {{ describe(e) }}
              </li>
            }
          </ol>
        </div>

        <details class="vagas-descricao">
          <summary>Descrição da vaga</summary>
          <p>{{ d.job.description || 'Sem descrição.' }}</p>
        </details>

        <button type="button" class="botao botao-pequeno vagas-excluir" (click)="remove()">Excluir candidatura</button>
      } @else {
        <p class="vagas-vazio">Carregando...</p>
      }
    </aside>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ApplicationDrawer {
  readonly applicationId = input.required<string>();
  readonly closed = output<void>();
  protected readonly store = inject(JobStore);
  private readonly api = inject(JobApiService);
  protected readonly statuses = STATUSES;
  protected readonly detail = signal<ApplicationDetail | null>(null);
  protected readonly busy = signal(false);
  protected status: ApplicationStatus = 'Saved';
  protected statusNote = '';
  protected resumeId: string | null = null;
  protected appliedAt = '';
  protected nextStep = '';
  protected nextStepAt = '';
  protected notes = '';
  protected newNote = '';

  constructor() {
    effect(() => {
      const id = this.applicationId();
      this.detail.set(null);
      void this.store.run(async () => this.load(await this.api.getApplication(id)));
    });
  }

  protected describe(e: ApplicationEvent): string {
    switch (e.type) {
      case 'Created':
        return `Registrada como "${statusLabel(e.toStatus)}".`;
      case 'StatusChanged':
        return `Status: ${statusLabel(e.fromStatus)} → ${statusLabel(e.toStatus)}${e.note ? `. ${e.note}` : '.'}`;
      default:
        return e.note ?? '';
    }
  }

  protected changeStatus(): Promise<void> {
    return this.act(() => this.api.changeStatus(this.applicationId(), this.status, this.statusNote.trim() || null), true);
  }

  protected save(): Promise<void> {
    return this.act(
      () =>
        this.api.updateApplication(this.applicationId(), {
          resumeId: this.resumeId,
          appliedAt: toIso(this.appliedAt),
          nextStep: this.nextStep.trim() || null,
          nextStepAt: toIso(this.nextStepAt),
          notes: this.notes.trim() || null,
        }),
      true,
    );
  }

  protected addNote(): Promise<void> {
    return this.act(() => this.api.addNote(this.applicationId(), this.newNote.trim()), false);
  }

  protected analyze(): Promise<void> {
    return this.act(() => this.api.analyze(this.applicationId(), this.resumeId), true);
  }

  protected async remove(): Promise<void> {
    if (!window.confirm('Excluir esta candidatura e o histórico dela?')) return;
    const ok = await this.store.run(() => this.api.deleteApplication(this.applicationId()));
    if (ok) {
      this.store.info('Candidatura excluída.');
      this.closed.emit();
      await this.store.refresh();
    }
  }

  private async act(call: () => Promise<ApplicationDetail>, refreshLists: boolean): Promise<void> {
    this.busy.set(true);
    const ok = await this.store.run(async () => this.load(await call()));
    if (ok && refreshLists) void this.store.refresh();
    this.busy.set(false);
  }

  private load(d: ApplicationDetail): void {
    this.detail.set(d);
    this.status = d.status;
    this.statusNote = '';
    this.resumeId = d.resume?.id ?? null;
    this.appliedAt = toLocalInput(d.appliedAt);
    this.nextStep = d.nextStep ?? '';
    this.nextStepAt = toLocalInput(d.nextStepAt);
    this.notes = d.notes ?? '';
    this.newNote = '';
  }
}
