import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { JobApiService, Resume } from './job-api.service';
import { JobStore } from './job-store';

@Component({
  selector: 'app-job-resumes',
  imports: [DatePipe, FormsModule],
  template: `
    <section class="vagas-secao">
      <div class="vagas-titulo"><h2>Currículos</h2></div>
      <p class="vagas-meta">
        Cadastre cada versão que você envia (ex.: "Back-end .NET", "Full stack"). Cole o texto do currículo para a
        análise funcionar e, se quiser, o link do PDF (Google Drive, OneDrive...).
      </p>

      <div class="ticket-workspace">
        <form class="ticket-form" (ngSubmit)="save()">
          <h3>{{ editingId() ? 'Editar currículo' : 'Novo currículo' }}</h3>
          <label>Nome da versão <input name="name" [(ngModel)]="name" required maxlength="120" /></label>
          <label>Link do arquivo (opcional) <input name="fileUrl" [(ngModel)]="fileUrl" type="url" /></label>
          <label>
            Texto do currículo
            <textarea name="content" [(ngModel)]="content" required rows="12"></textarea>
          </label>
          <div class="vagas-acoes">
            <button type="submit" class="botao botao-principal" [disabled]="saving()">Salvar</button>
            @if (editingId()) {
              <button type="button" class="botao" (click)="reset()">Cancelar</button>
            }
          </div>
        </form>

        <div class="ticket-list">
          @if (store.resumes().length === 0) {
            <p class="ticket-empty">Nenhum currículo cadastrado.</p>
          }
          @for (r of store.resumes(); track r.id) {
            <article class="ticket-card">
              <div class="ticket-card-heading">
                <h4>{{ r.name }}</h4>
                <span class="vagas-meta">{{ r.updatedAt ?? r.createdAt | date: 'dd/MM/yyyy' }}</span>
              </div>
              <p class="vagas-resumo">{{ r.content.length > 220 ? r.content.slice(0, 220) + '…' : r.content }}</p>
              <div class="vagas-acoes">
                @if (r.fileUrl) {
                  <a class="botao botao-pequeno" [href]="r.fileUrl" target="_blank" rel="noopener">Abrir arquivo</a>
                }
                <button type="button" class="botao botao-pequeno" (click)="edit(r)">Editar</button>
                <button type="button" class="botao botao-pequeno" (click)="remove(r)">Excluir</button>
              </div>
            </article>
          }
        </div>
      </div>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobResumes {
  protected readonly store = inject(JobStore);
  private readonly api = inject(JobApiService);
  protected readonly editingId = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected name = '';
  protected content = '';
  protected fileUrl = '';

  protected edit(r: Resume): void {
    this.editingId.set(r.id);
    this.name = r.name;
    this.content = r.content;
    this.fileUrl = r.fileUrl ?? '';
  }

  protected reset(): void {
    this.editingId.set(null);
    this.name = '';
    this.content = '';
    this.fileUrl = '';
  }

  protected async save(): Promise<void> {
    this.saving.set(true);
    const body = { name: this.name, content: this.content, fileUrl: this.fileUrl.trim() || null };
    const id = this.editingId();
    const ok = await this.store.run(() => (id ? this.api.updateResume(id, body) : this.api.createResume(body)));
    if (ok) {
      this.store.info(`Currículo "${body.name}" salvo.`);
      this.reset();
      await this.store.refresh();
    }
    this.saving.set(false);
  }

  protected async remove(r: Resume): Promise<void> {
    if (!window.confirm(`Excluir o currículo "${r.name}"?`)) return;
    const ok = await this.store.run(() => this.api.deleteResume(r.id));
    if (ok) {
      this.store.info(`Currículo "${r.name}" excluído.`);
      await this.store.refresh();
    }
  }
}
