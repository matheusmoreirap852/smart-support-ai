import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { ArchitectureMap } from './architecture-map';
import { TicketConsole } from './ticket-console';
import { TriageFlow } from './triage-flow';
import { ADRS, BROKERS, DADOS, IA, IDEIAS, PAINEIS, REPO, RODAR } from './data';
import { PaymentsCheckout } from './payments-checkout';

@Component({
  selector: 'app-guide',
  imports: [ArchitectureMap, PaymentsCheckout, TicketConsole, TriageFlow],
  templateUrl: './guide.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Guide {
  protected readonly repo = REPO;
  protected readonly ideias = IDEIAS;
  protected readonly ia = IA;
  protected readonly brokers = BROKERS;
  protected readonly dados = DADOS;
  protected readonly rodar = RODAR;
  protected readonly paineis = PAINEIS;
  protected readonly adrs = ADRS;

  private readonly idIdeia = signal(IDEIAS[0].id);
  protected readonly ideia = computed(() => IDEIAS.find((i) => i.id === this.idIdeia())!);
  protected readonly copiado = signal<string | null>(null);

  protected escolherIdeia(id: string) {
    this.idIdeia.set(id);
  }

  protected async copiar(comando: string) {
    try {
      await navigator.clipboard.writeText(comando);
      this.copiado.set(comando);
      setTimeout(() => this.copiado.set(null), 1800);
    } catch {
      this.copiado.set(null);
    }
  }
}
