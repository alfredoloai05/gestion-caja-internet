import { HttpClient } from '@angular/common/http';
import { Component, NgModule, inject, signal } from '@angular/core';
import { RouterModule } from '@angular/router';
import { Auth, Role, roles, states } from '../core/auth';

interface Welcome { attendedToday: number; pendingUsers: { id: number; username: string }[] }

@Component({ standalone: false, templateUrl: './welcome.component.html' })
export class WelcomeComponent {
  readonly auth = inject(Auth);
  readonly roles = roles;
  readonly states = states;
  readonly overview = signal<Welcome | null>(null);
  readonly scope: Record<Role, string> = {
    ADMIN: 'En todas las cajas.', GESTOR: 'De los turnos que asignaste.',
    CAJERO: 'Atendidos por ti.', CLIENTE: 'De tus trámites de hoy.'
  };
  private http = inject(HttpClient);

  constructor() { this.http.get<Welcome>('/api/welcome').subscribe({ next: data => this.overview.set(data), error: () => {} }); }
}

@NgModule({ declarations: [WelcomeComponent], imports: [RouterModule.forChild([{ path: '', component: WelcomeComponent }])] })
export class WelcomeModule {}
