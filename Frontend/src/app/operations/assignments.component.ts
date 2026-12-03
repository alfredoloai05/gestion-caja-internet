import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, Validators } from '@angular/forms';
import { firstValueFrom, forkJoin, of } from 'rxjs';
import { Auth } from '../core/auth';
import { apiMessage } from '../core/api-message';
import { UsersApi } from '../users/users.api';
import { OperationsApi } from './operations.api';
import { Feedback } from '../core/feedback';
import { attentionTypes, AttentionType, Box, Cashier, Ticket, ticketStates } from './operations.models';

@Component({
  standalone: false,
  selector: 'app-assignments',
  templateUrl: './assignments.component.html',
  styleUrls: ['./operations.css'],
})
export class AssignmentsComponent implements OnInit {
  private readonly api = inject(OperationsApi);
  private readonly usersApi = inject(UsersApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly feedback = inject(Feedback);
  readonly auth = inject(Auth);
  readonly manager = this.auth.user()?.role === 'GESTOR';
  readonly boxes = signal<Box[]>([]);
  readonly cashiers = signal<Cashier[]>([]);
  readonly tickets = signal<Ticket[]>([]);
  readonly busy = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly editing = signal<Ticket | null>(null);
  readonly editingBox = signal<Box | null>(null);
  readonly selectedCashiers = signal<number[]>([]);
  readonly attentionTypes = attentionTypes;
  readonly ticketStates = ticketStates;
  readonly typeOptions = Object.keys(attentionTypes) as AttentionType[];
  readonly boxForm = this.fb.group({ name: ['', Validators.required] });
  readonly teamBox = this.fb.control(0, Validators.min(1));
  readonly ticketForm = this.fb.group({
    boxId: [0, Validators.min(1)],
    cashierId: [0, Validators.min(1)],
    type: this.fb.control<AttentionType>('AC'),
  });

  ngOnInit(): void { void this.refresh(); }

  private async load(): Promise<void> {
    const data = await firstValueFrom(forkJoin({
      boxes: this.api.boxes(),
      users: this.manager ? this.usersApi.list() : of([] as Cashier[]),
      tickets: this.manager ? this.api.tickets() : of([] as Ticket[]),
    }));
    this.boxes.set(data.boxes);
    this.cashiers.set(data.users.filter(u => u.role === 'CAJERO' && u.status === 'ACTIVE'));
    this.tickets.set(data.tickets);
    const firstBoxId = data.boxes.find(b => b.active)?.id ?? 0;
    if (!this.activeBoxes.some(b => b.id === this.teamBox.value)) this.teamBox.setValue(firstBoxId);
    if (!this.activeBoxes.some(b => b.id === this.ticketForm.controls.boxId.value)) {
      this.ticketForm.controls.boxId.setValue(firstBoxId);
    }
    this.teamChanged();
    this.ticketBoxChanged();
  }

  get activeBoxes(): Box[] { return this.boxes().filter(b => b.active); }

  get eligibleCashiers(): Cashier[] {
    const box = this.boxes().find(b => b.id === this.ticketForm.controls.boxId.value);
    return this.cashiers().filter(c => box?.cashierIds.includes(c.id));
  }

  teamChanged(): void {
    const box = this.boxes().find(b => b.id === this.teamBox.value);
    this.selectedCashiers.set([...(box?.cashierIds ?? [])]);
  }

  toggleCashier(id: number, checked: boolean): void {
    const ids = this.selectedCashiers().filter(value => id !== value);
    this.selectedCashiers.set(checked ? [...ids, id] : ids);
  }

  ticketBoxChanged(): void {
    const control = this.ticketForm.controls.cashierId;
    if (!this.eligibleCashiers.some(c => c.id === control.value)) control.setValue(this.eligibleCashiers[0]?.id ?? 0);
  }

  boxName(id: number): string { return this.boxes().find(b => b.id === id)?.name ?? 'Caja ' + id; }
  cashierName(id: number): string { return this.cashiers().find(c => c.id === id)?.username ?? 'Cajero ' + id; }
  canEdit(t: Ticket): boolean { return t.status === 'PENDIENTE' && t.managerId === this.auth.user()?.id; }

  async refresh(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try { await this.readAssignments(); }
    finally { this.busy.set(false); }
  }

  private async readAssignments(): Promise<void> {
    this.loadError.set(null);
    try { await this.load(); }
    catch (error) { this.loadError.set(apiMessage(error, 'No se pudo cargar la información de cajas y turnos.')); }
  }

  private async change(action: () => Promise<unknown>, message: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.actionError.set(null);
    try {
      await action();
      this.feedback.ok(message);
      await this.readAssignments();
    } catch (error) {
      this.actionError.set(apiMessage(error, 'No se pudo guardar el cambio.'));
    }
    finally { this.busy.set(false); }
  }

  saveTeam(): void {
    if (this.teamBox.invalid || this.selectedCashiers().length > 2) return;
    void this.change(() => firstValueFrom(this.api.assignCashiers(this.teamBox.value, this.selectedCashiers())), 'Asignación guardada.');
  }

  editTicket(ticket: Ticket): void {
    this.editing.set(ticket);
    this.ticketForm.setValue({ boxId: ticket.boxId, cashierId: ticket.cashierId, type: ticket.type });
    this.ticketBoxChanged();
    document.getElementById('ticket-heading')?.focus();
  }

  saveTicket(): void {
    if (this.ticketForm.invalid) { this.ticketForm.markAllAsTouched(); return; }
    const id = this.editing()?.id;
    const data = this.ticketForm.getRawValue();
    void this.change(async () => {
      await firstValueFrom<unknown>(id ? this.api.updateTicket(id, data) : this.api.createTicket(data));
      this.editing.set(null);
    }, id ? 'Turno actualizado.' : 'Turno asignado.');
  }

  removeTicket(ticket: Ticket): void {
    if (!window.confirm('¿Anular el turno ' + ticket.code + '?')) return;
    void this.change(async () => {
      await firstValueFrom(this.api.cancelTicket(ticket.id));
      if (this.editing()?.id === ticket.id) this.editing.set(null);
    }, 'Turno anulado.');
  }

  editBox(box: Box | null): void {
    this.editingBox.set(box);
    this.boxForm.setValue({ name: box?.name ?? '' });
  }

  saveBox(): void {
    const name = this.boxForm.controls.name.value.trim();
    if (!name) return;
    const id = this.editingBox()?.id;
    void this.change(async () => {
      await firstValueFrom<unknown>(id ? this.api.renameBox(id, name) : this.api.createBox(name));
      this.editBox(null);
    }, id ? 'Caja actualizada.' : 'Caja creada.');
  }

  removeBox(box: Box): void {
    if (!window.confirm('¿Desactivar ' + box.name + '?')) return;
    void this.change(async () => {
      await firstValueFrom(this.api.deactivateBox(box.id));
      if (this.editingBox()?.id === box.id) this.editBox(null);
    }, 'Caja desactivada.');
  }
}
