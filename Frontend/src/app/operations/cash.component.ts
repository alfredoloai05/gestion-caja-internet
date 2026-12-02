import { HttpClient } from '@angular/common/http';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, Validators } from '@angular/forms';
import { firstValueFrom, forkJoin, Observable } from 'rxjs';
import { Auth } from '../core/auth';
import { Feedback } from '../core/feedback';
import {
  activeContract, attentionTypes, businessToday, Box, Client, Contract, InternetService, PaymentMethod, Ticket, ticketStates,
} from './operations.models';

@Component({
  standalone: false,
  selector: 'app-cash',
  templateUrl: './cash.component.html',
  styleUrls: ['./operations.css'],
})
export class CashComponent implements OnInit {
  private readonly api = inject(HttpClient);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly feedback = inject(Feedback);
  private readonly auth = inject(Auth);
  readonly busy = signal(false);
  readonly boxes = signal<Box[]>([]);
  readonly tickets = signal<Ticket[]>([]);
  readonly services = signal<InternetService[]>([]);
  readonly methods = signal<PaymentMethod[]>([]);
  readonly client = signal<Client | null>(null);
  readonly contracts = signal<Contract[]>([]);
  readonly searched = signal(false);
  readonly attentionTypes = attentionTypes;
  readonly businessToday = businessToday;
  readonly ticketStates = ticketStates;
  readonly mine = computed(() => this.boxes().find(b => b.active && b.ownedBySession));
  readonly activeTicket = computed(() => this.tickets().find(t =>
    t.cashierId === this.auth.user()?.id && t.status === 'EN_ATENCION' && t.boxId === this.mine()?.id));
  readonly pending = computed(() => this.tickets().filter(t =>
    t.cashierId === this.auth.user()?.id && t.status === 'PENDIENTE'));
  readonly identification = this.fb.control('', [Validators.required, Validators.pattern(/^[0-9]{10,13}$/)]);
  readonly form = this.fb.group({
    serviceId: [0], paymentMethodId: [0], contractId: [0], endDate: [''], amount: this.fb.control<number | null>(null),
  });

  async ngOnInit(): Promise<void> {
    const id: string = window.history.state?.identification ?? '';
    await this.refresh();
    if (this.activeTicket() && /^[0-9]{10,13}$/.test(id)) {
      this.identification.setValue(id);
      await this.findClient();
    }
  }

  private async load(): Promise<void> {
    const previous = this.activeTicket()?.id;
    const state = await firstValueFrom(forkJoin({
      boxes: this.api.get<Box[]>('/api/boxes'),
      tickets: this.api.get<Ticket[]>('/api/tickets'),
      services: this.api.get<InternetService[]>('/api/services'),
      methods: this.api.get<PaymentMethod[]>('/api/payment-methods'),
    }));
    this.boxes.set(state.boxes.filter(b => b.active));
    this.tickets.set(state.tickets);
    this.services.set(state.services);
    this.methods.set(state.methods);
    if (previous !== this.activeTicket()?.id) this.resetClient();
  }

  async refresh(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try { await this.load(); } catch {}
    finally { this.busy.set(false); }
  }

  async transition(request: Observable<unknown>, message: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await firstValueFrom(request);
      this.feedback.ok(message);
      await this.load();
    } catch {}
    finally { this.busy.set(false); }
  }

  open(box: Box): void {
    void this.transition(this.api.post('/api/boxes/' + box.id + '/open', {}), 'Caja abierta.');
  }

  close(box: Box): void {
    if (this.activeTicket() && !window.confirm('Al cerrar la caja, el turno en atención volverá a pendiente. ¿Cerrar?')) return;
    void this.transition(this.api.post('/api/boxes/' + box.id + '/close', {}), 'Caja cerrada.');
  }

  start(ticket: Ticket): void {
    void this.transition(this.api.post('/api/tickets/' + ticket.id + '/start', {}), 'Turno en atención.');
  }

  resetClient(clearId = true): void {
    this.client.set(null);
    this.contracts.set([]);
    this.searched.set(false);
    if (clearId) this.identification.reset();
    this.form.reset();
  }

  async findClient(): Promise<void> {
    if (this.identification.invalid || this.busy()) { this.identification.markAsTouched(); return; }
    this.resetClient(false);
    this.busy.set(true);
    try {
      const clients = await firstValueFrom(this.api.get<Client[]>('/api/clients',
        { params: { identification: this.identification.value } }));
      const client = clients[0];
      if (client?.active) {
        const contracts = await firstValueFrom(this.api.get<Contract[]>('/api/contracts', { params: { clientId: client.id } }));
        this.contracts.set(contracts.filter(activeContract));
        if (this.contracts().length === 1) this.form.controls.contractId.setValue(this.contracts()[0].id);
      }
      this.client.set(client ?? null);
      this.searched.set(true);
    } catch {}
    finally { this.busy.set(false); }
  }

  get selectedContract(): Contract | undefined {
    return this.contracts().find(c => c.id === this.form.controls.contractId.value);
  }

  get serviceOptions(): InternetService[] {
    const currentSpeed = this.services().find(s => s.id === this.selectedContract?.serviceId)?.speedMbps;
    return this.services().filter(s => s.active && (this.activeTicket()?.type !== 'CS' || s.speedMbps !== currentSpeed));
  }

  get methodOptions(): PaymentMethod[] {
    return this.methods().filter(m => m.active && (this.activeTicket()?.type !== 'FP' || m.id !== this.selectedContract?.paymentMethodId));
  }

  contractName(contract: Contract): string {
    const service = this.services().find(s => s.id === contract.serviceId);
    return '#' + contract.id + ' · ' + (service?.name ?? 'Servicio ' + contract.serviceId);
  }

  methodName(id: number): string { return this.methods().find(m => m.id === id)?.name ?? 'Forma de pago ' + id; }
  boxName(id: number): string { return this.boxes().find(b => b.id === id)?.name ?? 'Caja ' + id; }

  contractChanged(): void {
    this.form.patchValue({ serviceId: 0, paymentMethodId: 0, amount: null });
  }

  get canSubmit(): boolean {
    const t = this.activeTicket();
    if (!t || !this.client()?.active || this.busy()) return false;
    const values = this.form.getRawValue();
    if (t.type !== 'AC' && !this.selectedContract) return false;
    switch (t.type) {
      case 'AC': return this.serviceOptions.some(s => s.id === values.serviceId)
        && this.methodOptions.some(m => m.id === values.paymentMethodId) && values.endDate >= businessToday();
      case 'PS': return values.amount !== null && values.amount > 0 && Math.abs(values.amount * 100 - Math.round(values.amount * 100)) < 0.000001;
      case 'CS': return this.serviceOptions.some(s => s.id === values.serviceId);
      case 'FP': return this.methodOptions.some(m => m.id === values.paymentMethodId);
      case 'CC': return true;
    }
  }

  submit(): void {
    const ticket = this.activeTicket();
    const client = this.client();
    if (!ticket || !client || !this.canSubmit) return;
    const { serviceId, paymentMethodId, endDate, amount, contractId } = this.form.getRawValue();
    const contractUrl = '/api/contracts/' + contractId;
    const turnId = ticket.id;
    let request: Observable<unknown>;
    switch (ticket.type) {
      case 'AC':
        request = this.api.post('/api/contracts', { turnId, clientId: client.id, serviceId, paymentMethodId, endDate });
        break;
      case 'PS':
        request = this.api.post(contractUrl + '/payments', { turnId, amount });
        break;
      case 'CS':
        request = this.api.post(contractUrl + '/replace', { turnId, serviceId });
        break;
      case 'FP':
        request = this.api.put(contractUrl + '/payment-method', { turnId, paymentMethodId });
        break;
      case 'CC':
        if (!window.confirm('¿Cancelar el contrato #' + contractId + ' de ' + client.firstName + ' ' + client.lastName + '?')) return;
        request = this.api.delete(contractUrl, { params: { turnId } });
        break;
    }
    void this.transition(request, 'Operación registrada. Turno ' + ticket.code + ' atendido.');
  }
}
