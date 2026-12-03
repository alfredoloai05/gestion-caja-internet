import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { AuthUser } from '../core/auth';

export type StaffRole = 'CAJERO' | 'GESTOR';
export const staffStatuses = ['ACTIVE', 'BLOCKED', 'INACTIVE'] as const;
type StaffStatus = typeof staffStatuses[number];
export interface StaffDetails {
  username: string;
  role: StaffRole;
  identification: string;
  email: string;
}
export type StaffInput = StaffDetails & { password: string };

@Injectable({ providedIn: 'root' })
export class UsersApi {
  private readonly http = inject(HttpClient);

  list() { return this.http.get<AuthUser[]>('/api/users'); }
  create(input: StaffInput) { return this.http.post<AuthUser>('/api/users', input); }
  update(id: number, input: StaffDetails) { return this.http.put<AuthUser>('/api/users/' + id, input); }
  approve(id: number) { return this.http.post<AuthUser>('/api/users/' + id + '/approve', {}); }

  changeStatus(id: number, status: StaffStatus) {
    return this.http.patch<AuthUser>('/api/users/' + id + '/status', { status });
  }

  remove(id: number) { return this.http.delete<void>('/api/users/' + id); }

  importUsers(rows: StaffInput[]) {
    return this.http.post<{ count: number }>('/api/users/import', rows);
  }
}
