import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { CAMADAS, NOS, REPO } from './data';

@Component({
  selector: 'app-architecture-map',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mapa">
      <div class="mapa-colunas">
        @for (camada of camadas; track camada.id) {
          <div class="coluna" [class.coluna-nucleo]="camada.id === 'nucleo'">
            <p class="coluna-titulo">{{ camada.titulo }}</p>
            <p class="coluna-legenda">{{ camada.legenda }}</p>
            <div class="coluna-nos">
              @for (no of nosDa(camada.id); track no.id) {
                <button
                  type="button"
                  class="no"
                  [class.no-ativo]="no.id === selecionado().id"
                  [class.no-ligado]="ligados().has(no.id)"
                  [attr.aria-pressed]="no.id === selecionado().id"
                  (click)="selecionar(no.id)"
                >
                  <span class="no-nome">{{ no.nome }}</span>
                  <span class="no-rotulo">{{ no.rotulo }}</span>
                </button>
              }
            </div>
          </div>
        }
      </div>

      <article class="painel" aria-live="polite">
        <p class="painel-camada">{{ camadaDoSelecionado() }}</p>
        <h3>{{ selecionado().nome }}</h3>
        <p class="painel-resumo">{{ selecionado().resumo }}</p>
        <ul>
          @for (linha of selecionado().detalhes; track linha) {
            <li>{{ linha }}</li>
          }
        </ul>
        <div class="chips">
          @for (tec of selecionado().tecnologias; track tec) {
            <span class="chip">{{ tec }}</span>
          }
        </div>
        @if (vizinhos().length) {
          <p class="painel-fala">
            Fala com
            @for (v of vizinhos(); track v.id) {
              <button type="button" class="link-no" (click)="selecionar(v.id)">{{ v.nome }}</button>
            }
          </p>
        }
        @if (selecionado().caminho; as caminho) {
          <a class="painel-codigo" [href]="repo + '/tree/main/' + caminho" target="_blank" rel="noopener">
            <code>{{ caminho }}</code>
            <span>ver no GitHub</span>
          </a>
        }
      </article>
    </div>
  `,
})
export class ArchitectureMap {
  protected readonly camadas = CAMADAS;
  protected readonly repo = REPO;
  private readonly idSelecionado = signal('application');

  protected readonly selecionado = computed(() => NOS.find((n) => n.id === this.idSelecionado())!);

  protected readonly ligados = computed(() => {
    const atual = this.selecionado();
    const ids = new Set<string>(atual.falaCom);
    for (const no of NOS) {
      if (no.falaCom.includes(atual.id)) ids.add(no.id);
    }
    return ids;
  });

  protected readonly vizinhos = computed(() => NOS.filter((n) => this.selecionado().falaCom.includes(n.id)));

  protected readonly camadaDoSelecionado = computed(
    () => CAMADAS.find((c) => c.id === this.selecionado().camada)!.titulo,
  );

  protected nosDa(camada: string) {
    return NOS.filter((n) => n.camada === camada);
  }

  protected selecionar(id: string) {
    this.idSelecionado.set(id);
  }
}
