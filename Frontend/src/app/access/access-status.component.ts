import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Auth } from '../core/auth';
import { ScreenErrorComponent } from '../core/screen-error.component';

@Component({
  imports: [RouterLink, ScreenErrorComponent],
  template: `
    <section class="panel access-status">
      @if (target) {
        <h1>No se pudo verificar el acceso</h1>
        <app-screen-error [message]="error()" [busy]="busy()" [retryable]="true" (retry)="check()" />
      } @else {
        <h1>Acceso restringido</h1>
        <p>Elige una opción disponible del menú.</p>
      }
      @if (!auth.user()) { <a routerLink="/login">Ir al inicio de sesión</a> }
    </section>
  `
})
export class AccessStatusComponent {
  readonly auth = inject(Auth);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  get target(): string | null { return this.route.snapshot.queryParamMap.get('volver'); }
  readonly busy = signal(false);
  readonly error = signal('Comprueba la conexión con el servidor y vuelve a intentarlo.');

  async check(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    const status = await this.auth.refresh();
    this.busy.set(false);
    if (status === 'unavailable') return;
    const url = this.target?.startsWith('/') && !this.target.startsWith('//') ? this.target : this.auth.landing();
    await this.router.navigateByUrl(status === 'anonymous' ? '/login' : url);
  }
}
