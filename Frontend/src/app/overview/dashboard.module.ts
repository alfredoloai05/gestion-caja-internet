import { Component, NgModule, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { finalize } from 'rxjs';
import { apiMessage } from '../core/api-message';
import { ScreenErrorComponent } from '../core/screen-error.component';
import { businessToday } from '../operations/operations.models';
import { Dashboard, OverviewApi } from './overview.api';

@Component({ standalone: false, templateUrl: './dashboard.component.html' })
export class DashboardComponent {
  private readonly api = inject(OverviewApi);
  readonly report = signal<Dashboard | null>(null);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly readFailed = signal(false);
  readonly groups = [
    { key: 'boxes', title: 'Cajas' }, { key: 'cashiers', title: 'Cajeros' }, { key: 'managers', title: 'Gestores' }
  ] as const;
  from = businessToday();
  to = this.from;
  constructor() { this.load(); }

  load(): void {
    if (this.busy()) return;
    this.readFailed.set(false);
    if (!this.from || !this.to || this.from > this.to) {
      this.error.set('Elige un período válido. La fecha inicial debe ser anterior o igual a la final.');
      return;
    }
    this.error.set(null);
    this.busy.set(true);
    this.api.dashboard(this.from, this.to).pipe(finalize(() => this.busy.set(false))).subscribe({
      next: report => this.report.set(report),
      error: error => {
        this.readFailed.set(true);
        this.error.set(apiMessage(error, 'No se pudieron cargar los indicadores.'));
      }
    });
  }
}

@NgModule({ declarations: [DashboardComponent], imports: [FormsModule, ScreenErrorComponent, RouterModule.forChild([{ path: '', component: DashboardComponent }])] })
export class DashboardModule {}
