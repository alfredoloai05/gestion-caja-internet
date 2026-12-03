import { Component, NgModule, inject, signal } from '@angular/core';
import { RouterModule } from '@angular/router';
import { finalize } from 'rxjs';
import { apiMessage } from '../core/api-message';
import { Auth, Role, roles, states } from '../core/auth';
import { ScreenErrorComponent } from '../core/screen-error.component';
import { OverviewApi, Welcome } from './overview.api';

@Component({ standalone: false, templateUrl: './welcome.component.html' })
export class WelcomeComponent {
  readonly auth = inject(Auth);
  readonly roles = roles;
  readonly states = states;
  readonly overview = signal<Welcome | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly scope: Record<Role, string> = {
    ADMIN: 'En todas las cajas.', GESTOR: 'De los turnos que asignaste.',
    CAJERO: 'Atendidos por ti.', CLIENTE: 'De tus trámites de hoy.'
  };
  private readonly api = inject(OverviewApi);

  constructor() { this.load(); }

  load(): void {
    if (this.busy()) return;
    this.error.set(null);
    this.busy.set(true);
    this.api.welcome().pipe(finalize(() => this.busy.set(false))).subscribe({
      next: data => this.overview.set(data),
      error: error => this.error.set(apiMessage(error, 'No se pudo cargar tu actividad de hoy.'))
    });
  }
}

@NgModule({ declarations: [WelcomeComponent], imports: [ScreenErrorComponent, RouterModule.forChild([{ path: '', component: WelcomeComponent }])] })
export class WelcomeModule {}
