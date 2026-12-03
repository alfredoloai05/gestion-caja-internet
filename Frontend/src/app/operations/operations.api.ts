import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { AttentionType, Box, Ticket } from './operations.models';

interface TicketInput { boxId: number; cashierId: number; type: AttentionType }
interface Created { id: number }

@Injectable({ providedIn: 'root' })
export class OperationsApi {
  private readonly http = inject(HttpClient);

  boxes() { return this.http.get<Box[]>('/api/boxes'); }
  tickets() { return this.http.get<Ticket[]>('/api/tickets'); }

  assignCashiers(boxId: number, cashierIds: number[]) {
    return this.http.put<void>('/api/boxes/' + boxId + '/cashiers', { cashierIds });
  }

  createBox(name: string) { return this.http.post<Created>('/api/boxes', { name }); }
  renameBox(id: number, name: string) { return this.http.put<void>('/api/boxes/' + id, { name }); }
  deactivateBox(id: number) { return this.http.delete<void>('/api/boxes/' + id); }
  openBox(id: number) { return this.http.post<void>('/api/boxes/' + id + '/open', {}); }
  closeBox(id: number) { return this.http.post<void>('/api/boxes/' + id + '/close', {}); }

  createTicket(input: TicketInput) { return this.http.post<Created>('/api/tickets', input); }
  updateTicket(id: number, input: TicketInput) { return this.http.put<void>('/api/tickets/' + id, input); }
  cancelTicket(id: number) { return this.http.delete<void>('/api/tickets/' + id); }
  startTicket(id: number) { return this.http.post<void>('/api/tickets/' + id + '/start', {}); }
}
