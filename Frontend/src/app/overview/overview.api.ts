import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';

interface Indicator { id: number; name: string; assigned: number; attended: number }
export interface Dashboard {
  activeSessions: number;
  inactiveSessions: number;
  blockedUsers: number;
  boxes: Indicator[];
  cashiers: Indicator[];
  managers: Indicator[];
}
export interface Welcome {
  attendedToday: number;
  pendingUsers: { id: number; username: string }[];
}

@Injectable({ providedIn: 'root' })
export class OverviewApi {
  private readonly http = inject(HttpClient);

  welcome() { return this.http.get<Welcome>('/api/welcome'); }

  dashboard(from: string, to: string) {
    return this.http.get<Dashboard>('/api/dashboard', { params: { from, to } });
  }
}
