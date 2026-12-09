import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { ATORES, PASSOS } from './data';

@Component({
  selector: 'app-triage-flow',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="fluxo">
      <div class="atores" [style.--colunas]="atores.length">
        @for (ator of atores; track ator) {
          <div
            class="ator"
            [class.ator-origem]="ator === passo().de"
            [class.ator-destino]="ator === passo().para"
          >
            <span class="ator-nome">{{ ator }}</span>
            <span class="ator-papel">
              @if (ator === passo().de) { envia }
              @else if (ator === passo().para) { recebe }
            </span>
          </div>
        }
      </div>

      <div class="passo">
        <p class="passo-numero">Passo {{ indice() + 1 }} de {{ passos.length }}</p>
        <h3>{{ passo().titulo }}</h3>
        <p class="passo-rota"><b>{{ passo().de }}</b> <span aria-hidden="true">→</span> <b>{{ passo().para }}</b></p>
        <p class="passo-texto">{{ passo().texto }}</p>
        <p class="passo-estado">Estado do ticket <span class="estado">{{ passo().estado }}</span></p>
      </div>

      <div class="fluxo-controles">
        <button type="button" class="botao" (click)="anterior()" [disabled]="indice() === 0">Anterior</button>
        <button type="button" class="botao botao-principal" (click)="alternar()">
          {{ tocando() ? 'Pausar' : indice() === passos.length - 1 ? 'Recomeçar' : 'Reproduzir' }}
        </button>
        <button type="button" class="botao" (click)="proximo()" [disabled]="indice() === passos.length - 1">
          Próximo
        </button>
        <ol class="trilha" aria-label="Passos do fluxo">
          @for (p of passos; track p.titulo; let i = $index) {
            <li>
              <button
                type="button"
                class="ponto"
                [class.ponto-feito]="i <= indice()"
                [attr.aria-label]="'Ir para o passo ' + (i + 1) + ': ' + p.titulo"
                [attr.aria-current]="i === indice() ? 'step' : null"
                (click)="ir(i)"
              ></button>
            </li>
          }
        </ol>
      </div>
    </div>
  `,
})
export class TriageFlow {
  protected readonly passos = PASSOS;
  protected readonly atores = ATORES;
  protected readonly indice = signal(0);
  protected readonly tocando = signal(false);
  protected readonly passo = computed(() => PASSOS[this.indice()]);
  private timer: ReturnType<typeof setInterval> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.parar());
  }

  protected ir(i: number) {
    this.parar();
    this.indice.set(i);
  }

  protected anterior() {
    this.ir(Math.max(0, this.indice() - 1));
  }

  protected proximo() {
    this.ir(Math.min(PASSOS.length - 1, this.indice() + 1));
  }

  protected alternar() {
    if (this.tocando()) {
      this.parar();
      return;
    }
    if (this.indice() === PASSOS.length - 1) this.indice.set(0);
    this.tocando.set(true);
    this.timer = setInterval(() => {
      if (this.indice() >= PASSOS.length - 1) {
        this.parar();
        return;
      }
      this.indice.update((i) => i + 1);
    }, 2600);
  }

  private parar() {
    if (this.timer) clearInterval(this.timer);
    this.timer = null;
    this.tocando.set(false);
  }
}
