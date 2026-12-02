import { HttpClient } from '@angular/common/http';
import { Component, NgModule, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { finalize } from 'rxjs';
import { Feedback } from '../core/feedback';

interface Indicator { id: number; name: string; assigned: number; attended: number }
interface Dashboard {
  activeSessions: number; inactiveSessions: number; blockedUsers: number;
  boxes: Indicator[]; cashiers: Indicator[]; managers: Indicator[];
}

@Component({ standalone: false, templateUrl: './dashboard.component.html' })
export class DashboardComponent {
  private http = inject(HttpClient);
  private feedback = inject(Feedback);
  readonly report = signal<Dashboard | null>(null);
  readonly busy = signal(false);
  readonly groups = [
    { key: 'boxes', title: 'Cajas' }, { key: 'cashiers', title: 'Cajeros' }, { key: 'managers', title: 'Gestores' }
  ] as const;
  from = new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Guayaquil', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
  to = this.from;
  constructor() { this.load(); }

  load(): void {
    if (!this.from || !this.to || this.from > this.to) {
      this.feedback.error('Elige un período válido. La fecha inicial debe ser anterior o igual a la final.');
      return;
    }
    if (this.busy()) return;
    this.busy.set(true);
    this.http.get<Dashboard>('/api/dashboard', { params: { from: this.from, to: this.to } })
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({ next: report => this.report.set(report), error: () => {} });
  }
}

@NgModule({ declarations: [DashboardComponent], imports: [FormsModule, RouterModule.forChild([{ path: '', component: DashboardComponent }])] })
export class DashboardModule {}
