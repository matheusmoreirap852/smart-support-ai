import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from './auth.service';
import { CreateTicketRequest, Ticket, TicketApiService } from './ticket-api.service';

@Component({
  selector: 'app-ticket-console',
  imports: [DatePipe, FormsModule],
  template: `
    <div class="ticket-console">
      <div class="ticket-console-intro">
        <div>
          <p class="sobretitulo">API SmartSupport · REST + JWT</p>
          <h3>Entre para trabalhar com tickets</h3>
          <p>O login é feito pela Microsoft. A aplicação não guarda senha nem inclui segredos no navegador.</p>
        </div>
        @if (auth.account(); as account) {
          <div class="ticket-account">
            <span>Conectado como <b>{{ account.name || account.username }}</b></span>
            <button type="button" class="botao" (click)="signOut()">Sair</button>
          </div>
        } @else {
          <button
            type="button"
            class="botao botao-principal"
            [disabled]="!auth.configured || signingIn()"
            (click)="signIn()"
          >
            {{ signingIn() ? 'Redirecionando...' : 'Entrar com Microsoft' }}
          </button>
        }
      </div>

      @if (!auth.configured) {
        <p class="ticket-message ticket-message-info" role="status">
          Login ainda não configurado. Registre os aplicativos SPA e API no Microsoft Entra e preencha
          os IDs e o escopo em <code>public/config.json</code>.
        </p>
      }

      @if (message()) {
        <p class="ticket-message" [class.ticket-message-error]="isError()" role="status">{{ message() }}</p>
      }

      @if (auth.account()) {
        <div class="ticket-workspace">
          <form class="ticket-form" (ngSubmit)="createTicket()">
            <h3>Abrir ticket</h3>
            <label>
              Título
              <input name="title" [(ngModel)]="title" required maxlength="150" />
            </label>
            <label>
              Descrição
              <textarea name="description" [(ngModel)]="description" required rows="4"></textarea>
            </label>
            <label>
              E-mail para contato
              <input name="customerEmail" [(ngModel)]="customerEmail" required type="email" />
            </label>
            <button type="submit" class="botao botao-principal" [disabled]="saving()">
              {{ saving() ? 'Enviando...' : 'Criar ticket' }}
            </button>
          </form>

          <div class="ticket-list">
            <div class="ticket-list-heading">
              <h3>Tickets recentes</h3>
              <button type="button" class="botao" [disabled]="loading()" (click)="loadTickets()">
                {{ loading() ? 'Atualizando...' : 'Atualizar' }}
              </button>
            </div>
            @if (tickets().length === 0 && !loading()) {
              <p class="ticket-empty">Nenhum ticket encontrado. Crie o primeiro pelo formulário.</p>
            }
            @for (ticket of tickets(); track ticket.id) {
              <article class="ticket-card">
                <div class="ticket-card-heading">
                  <h4>{{ ticket.title }}</h4>
                  <span class="ticket-status">{{ ticket.status }}</span>
                </div>
                <p>{{ ticket.description }}</p>
                <dl>
                  <div><dt>Prioridade</dt><dd>{{ ticket.priority }}</dd></div>
                  <div><dt>Categoria</dt><dd>{{ ticket.category }}</dd></div>
                  <div><dt>Criado</dt><dd>{{ ticket.createdAt | date: 'short' }}</dd></div>
                </dl>
                @if (ticket.suggestedResponse) {
                  <p class="ticket-suggestion"><b>Sugestão da IA:</b> {{ ticket.suggestedResponse }}</p>
                }
                <button type="button" class="ticket-id" (click)="loadTicket(ticket.id)">
                  Consultar detalhes <code>{{ ticket.id }}</code>
                </button>
              </article>
            }
          </div>
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TicketConsole {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(TicketApiService);
  protected readonly tickets = signal<Ticket[]>([]);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly signingIn = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected title = '';
  protected description = '';
  protected customerEmail = '';

  constructor() {
    this.customerEmail = this.auth.account()?.username ?? '';
    if (this.auth.account()) void this.loadTickets();
  }

  protected async signIn(): Promise<void> {
    this.signingIn.set(true);
    await this.runAction(() => this.auth.signIn());
    this.signingIn.set(false);
  }

  protected async signOut(): Promise<void> {
    await this.runAction(() => this.auth.signOut());
  }

  protected async loadTickets(): Promise<void> {
    this.loading.set(true);
    await this.runAction(async () => {
      this.tickets.set(await this.api.listTickets());
      this.message.set('');
    });
    this.loading.set(false);
  }

  protected async createTicket(): Promise<void> {
    this.saving.set(true);
    const request: CreateTicketRequest = {
      title: this.title.trim(),
      description: this.description.trim(),
      customerEmail: this.customerEmail.trim(),
    };
    await this.runAction(async () => {
      const created = await this.api.createTicket(request);
      this.title = '';
      this.description = '';
      this.message.set(`Ticket ${created.id} criado. A triagem pode levar alguns instantes.`);
      this.isError.set(false);
      await this.loadTickets();
      this.message.set(`Ticket ${created.id} criado. A triagem pode levar alguns instantes.`);
    });
    this.saving.set(false);
  }

  protected async loadTicket(id: string): Promise<void> {
    await this.runAction(async () => {
      const ticket = await this.api.getTicket(id);
      this.message.set(
        `Ticket ${ticket.id}: ${ticket.status} · ${ticket.priority} · ${ticket.category}`,
      );
      this.isError.set(false);
    });
  }

  private async runAction(action: () => Promise<unknown>): Promise<void> {
    try {
      await action();
    } catch (error) {
      this.isError.set(true);
      this.message.set(this.describeError(error));
    }
  }

  private describeError(error: unknown): string {
    if (error instanceof HttpErrorResponse) {
      if (error.status === 0) return 'Não foi possível conectar à API. Verifique a rede e a configuração CORS.';
      if (error.status === 401) return 'Sessão expirada ou token inválido. Entre novamente.';
      if (error.status === 403) return 'Sua conta não tem os escopos necessários para esta operação.';
      const detail = error.error?.detail ?? error.error?.title;
      return typeof detail === 'string' ? detail : `A API retornou HTTP ${error.status}.`;
    }
    return error instanceof Error ? error.message : 'Ocorreu um erro inesperado.';
  }
}
