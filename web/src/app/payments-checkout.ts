import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { APP_RUNTIME_CONFIG } from './runtime-config';

interface ServiceOffer {
  id: string;
  name: string;
  description: string;
  unitAmount: number;
  currency: string;
}

interface CheckoutResponse {
  orderId: string;
  serviceName: string;
  amount: number;
  currency: string;
  status: string;
  checkoutUrl: string;
}

interface CheckoutAttempt {
  key: string;
  offerId: string;
  email: string;
}

@Component({
  selector: 'app-payments-checkout',
  imports: [FormsModule],
  template: `
    <div class="payments-console">
      @if (!baseUrl) {
        <p class="ticket-message ticket-message-info" role="status">
          A contratação online ainda não está disponível neste ambiente. O checkout será habilitado quando
          uma API de pagamentos estiver configurada.
        </p>
      } @else {
        @if (message()) {
          <p class="ticket-message" [class.ticket-message-error]="isError()" role="status">
            {{ message() }}
          </p>
        }
        @if (catalogError()) {
          <button type="button" class="botao" [disabled]="loading()" (click)="loadCatalog()">
            {{ loading() ? 'Tentando novamente...' : 'Tentar carregar serviços novamente' }}
          </button>
        }

        @if (loading()) {
          <p role="status">Carregando serviços...</p>
        } @else if (offers().length === 0 && !isError()) {
          <p class="ticket-empty">Nenhum serviço está disponível para contratação no momento.</p>
        }

        @if (offers().length > 0) {
          <div class="payments-grid">
            @for (offer of offers(); track offer.id) {
              <article class="payment-card">
                <div>
                  <h3>{{ offer.name }}</h3>
                  <p>{{ offer.description }}</p>
                </div>
                <p class="payment-price">
                  {{ formatAmount(offer.unitAmount, offer.currency) }}
                </p>
                <button
                  type="button"
                  class="botao"
                  [class.botao-principal]="selectedOfferId() === offer.id"
                  [attr.aria-pressed]="selectedOfferId() === offer.id"
                  (click)="selectOffer(offer)"
                >
                  {{ selectedOfferId() === offer.id ? 'Serviço selecionado' : 'Contratar serviço' }}
                </button>
              </article>
            }
          </div>
        }

        @if (selectedOffer(); as offer) {
          <form class="payment-form" (ngSubmit)="createCheckout()">
            <h3>Continuar para o pagamento</h3>
            <p>{{ offer.name }} · {{ formatAmount(offer.unitAmount, offer.currency) }}</p>
            <label>
              E-mail para identificar o pedido
              <input
                name="customerEmail"
                [(ngModel)]="customerEmail"
                type="email"
                required
                maxlength="254"
                autocomplete="email"
                (ngModelChange)="clearCheckout()"
              />
            </label>
            <button type="submit" class="botao botao-principal" [disabled]="saving() || !customerEmail.trim()">
              {{ saving() ? 'Preparando checkout...' : 'Gerar pagamento no Mercado Pago' }}
            </button>
          </form>
        }

        @if (checkout(); as result) {
          <div class="payment-result" role="status">
            <p>Pedido criado. O pagamento ainda precisa ser concluído e confirmado pelo Mercado Pago.</p>
            <a class="botao botao-principal" [href]="result.checkoutUrl" target="_blank" rel="noopener">
              Continuar para o Mercado Pago
            </a>
          </div>
        }
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaymentsCheckout {
  private readonly http = inject(HttpClient);
  private readonly config = inject(APP_RUNTIME_CONFIG);
  protected readonly baseUrl = this.config.paymentsApiBaseUrl.trim().replace(/\/+$/, '');
  protected readonly offers = signal<ServiceOffer[]>([]);
  protected readonly selectedOfferId = signal('');
  protected readonly selectedOffer = computed(
    () => this.offers().find((offer) => offer.id === this.selectedOfferId()) ?? null,
  );
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly catalogError = signal(false);
  protected readonly message = signal('');
  protected readonly isError = signal(false);
  protected readonly checkout = signal<CheckoutResponse | null>(null);
  protected customerEmail = '';
  private attempt: CheckoutAttempt | null = null;

  constructor() {
    if (this.baseUrl) void this.loadCatalog();
  }

  protected async loadCatalog(): Promise<void> {
    this.loading.set(true);
    this.catalogError.set(false);
    this.message.set('');
    this.isError.set(false);
    try {
      const offers = await firstValueFrom(
        this.http.get<ServiceOffer[]>(`${this.baseUrl}/api/v1/catalog`),
      );
      this.offers.set(offers);
      if (!offers.some((offer) => offer.id === this.selectedOfferId())) {
        this.selectedOfferId.set('');
      }
    } catch {
      this.catalogError.set(true);
      this.isError.set(true);
      this.message.set('Não foi possível carregar os serviços. Tente novamente mais tarde.');
    } finally {
      this.loading.set(false);
    }
  }

  protected selectOffer(offer: ServiceOffer): void {
    this.selectedOfferId.set(offer.id);
    this.checkout.set(null);
    this.message.set('');
    this.isError.set(false);
  }

  protected clearCheckout(): void {
    this.checkout.set(null);
  }

  protected formatAmount(amount: number, currency: string): string {
    return new Intl.NumberFormat('pt-BR', { style: 'currency', currency }).format(amount);
  }

  protected async createCheckout(): Promise<void> {
    const offer = this.selectedOffer();
    const email = this.customerEmail.trim();
    if (!offer || !email || this.saving()) return;

    if (!this.attempt || this.attempt.offerId !== offer.id || this.attempt.email !== email) {
      this.attempt = { key: crypto.randomUUID(), offerId: offer.id, email };
    }

    this.saving.set(true);
    this.checkout.set(null);
    this.message.set('');
    this.isError.set(false);
    try {
      const result = await firstValueFrom(
        this.http.post<CheckoutResponse>(
          `${this.baseUrl}/api/v1/checkouts`,
          { offerId: offer.id, customerEmail: email },
          { headers: new HttpHeaders({ 'Idempotency-Key': this.attempt.key }) },
        ),
      );
      this.checkout.set(result);
      this.attempt = null;
    } catch (error) {
      this.isError.set(true);
      this.message.set(describeCheckoutError(error));
    } finally {
      this.saving.set(false);
    }
  }
}

function describeCheckoutError(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    const detail = error.error?.detail;
    if (typeof detail === 'string' && detail.trim()) return detail;
    if (error.status === 0) return 'Não foi possível conectar à API de pagamentos.';
    if (error.status === 429) return 'Muitas tentativas seguidas. Aguarde um minuto e tente de novo.';
  }
  return 'Não foi possível iniciar o pagamento. Tente novamente.';
}
