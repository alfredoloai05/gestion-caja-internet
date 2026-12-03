import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Client } from './operations.models';

export type ClientInput = Omit<Client, 'id' | 'active'> & { active?: boolean };

@Injectable({ providedIn: 'root' })
export class ClientsApi {
  private readonly http = inject(HttpClient);

  list(identification: string) {
    return this.http.get<Client[]>('/api/clients', { params: identification ? { identification } : {} });
  }

  create(input: ClientInput) { return this.http.post<Client>('/api/clients', input); }
  update(id: number, input: ClientInput) { return this.http.put<Client>('/api/clients/' + id, input); }
  deactivate(id: number) { return this.http.delete<void>('/api/clients/' + id); }
  importClients(rows: ClientInput[]) {
    return this.http.post<{ imported: number }>('/api/clients/import', rows);
  }
}
