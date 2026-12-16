import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { Guide } from './guide';
import { JobTracker } from './jobs/job-tracker';

/**
 * Casca do site. O guia da arquitetura continua usando âncoras (#mapa, #fluxo...), então o
 * acompanhamento de vagas fica em "#/vagas" sem precisar do roteador (funciona no GitHub Pages).
 */
@Component({
  selector: 'app-root',
  imports: [Guide, JobTracker],
  template: `
    @if (onJobs()) {
      <app-job-tracker />
    } @else {
      <app-guide />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly onJobs = signal(isJobsHash());

  constructor() {
    const update = () => {
      const next = isJobsHash();
      if (next !== this.onJobs()) {
        this.onJobs.set(next);
        window.scrollTo({ top: 0 });
      }
    };
    window.addEventListener('hashchange', update);
    inject(DestroyRef).onDestroy(() => window.removeEventListener('hashchange', update));
  }
}

function isJobsHash(): boolean {
  return window.location.hash.startsWith('#/vagas');
}
