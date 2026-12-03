import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Role } from '../core/auth';

export interface MenuEntry {
  role: Role;
  path: string;
  label: string;
  position: number;
  active: boolean;
}

@Injectable({ providedIn: 'root' })
export class MenuApi {
  private readonly http = inject(HttpClient);

  list() { return this.http.get<MenuEntry[]>('/api/admin/menu'); }

  update(role: Role, input: Omit<MenuEntry, 'role'>) {
    return this.http.put<MenuEntry>('/api/admin/menu/' + role, input);
  }
}
