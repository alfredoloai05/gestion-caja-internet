import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, Validators } from '@angular/forms';
import { firstValueFrom, forkJoin } from 'rxjs';
import { apiMessage } from '../core/api-message';
import { readCsv } from '../core/csv';
import { Feedback } from '../core/feedback';
import { Box, Client } from './operations.models';
import { ClientsApi } from './clients.api';
import { OperationsApi } from './operations.api';

const identificationPattern = /^[0-9]{10,13}$/;
const positiveAddress = [Validators.required, Validators.minLength(20), Validators.maxLength(100)];
const columns = ['firstName', 'lastName', 'identification', 'email', 'phone', 'address', 'addressReference'] as const;

@Component({
  standalone: false,
  selector: 'app-clients',
  templateUrl: './clients.component.html',
  styleUrls: ['./operations.css'],
})
export class ClientsComponent implements OnInit {
  private readonly api = inject(ClientsApi);
  private readonly operations = inject(OperationsApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly feedback = inject(Feedback);
  readonly clients = signal<Client[]>([]);
  readonly boxes = signal<Box[]>([]);
  readonly openBox = computed(() => this.boxes().find(b => b.active && b.ownedBySession));
  readonly busy = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  readonly listError = signal<string | null>(null);
  readonly importError = signal<string | null>(null);
  readonly edited = signal<Client | null>(null);
  readonly lastCreatedIdentification = signal('');
  readonly importedFile = signal<File | null>(null);
  readonly csvColumns = columns.join(',');
  readonly search = this.fb.control('', Validators.pattern(identificationPattern));
  readonly form = this.fb.group({
    firstName: ['', Validators.required],
    lastName: ['', Validators.required],
    identification: ['', [Validators.required, Validators.pattern(identificationPattern)]],
    email: ['', [Validators.required, Validators.email]],
    phone: ['', [Validators.required, Validators.pattern(/^09[0-9]{8,}$/)]],
    address: ['', positiveAddress],
    addressReference: ['', positiveAddress],
    active: [true],
  });

  ngOnInit(): void {
    const id: string = window.history.state?.identification ?? '';
    if (identificationPattern.test(id)) {
      this.search.setValue(id);
      this.form.controls.identification.setValue(id);
    }
    void this.refresh();
  }

  private async load(): Promise<void> {
    this.loadError.set(null);
    try {
      const data = await firstValueFrom(forkJoin({
        clients: this.api.list(this.search.value.trim()),
        boxes: this.operations.boxes(),
      }));
      this.clients.set(data.clients);
      this.boxes.set(data.boxes);
    } catch (error) {
      this.loadError.set(apiMessage(error, 'No se pudo cargar la lista de clientes.'));
    }
  }

  async refresh(): Promise<void> {
    if (this.busy() || this.search.invalid) return;
    this.busy.set(true);
    try { await this.load(); }
    finally { this.busy.set(false); }
  }

  clearSearch(): void { this.search.reset(); void this.refresh(); }

  edit(client: Client): void {
    this.formError.set(null);
    this.edited.set(client);
    this.form.patchValue(client);
    this.form.markAsUntouched();
    document.getElementById('client-form-title')?.focus();
  }

  clearForm(): void { this.formError.set(null); this.edited.set(null); this.form.reset(); }

  async save(): Promise<void> {
    if (this.busy() || !this.openBox()) return;
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const id = this.edited()?.id;
    const data = this.form.getRawValue();
    this.formError.set(null);
    this.busy.set(true);
    try {
      await firstValueFrom(id ? this.api.update(id, data) : this.api.create(data));
      this.feedback.ok(id ? 'Cliente actualizado.' : 'Cliente registrado. Puede definir su contraseña con el correo registrado en Recuperar acceso.');
      this.lastCreatedIdentification.set(data.identification);
      this.clearForm();
      this.search.setValue(data.identification);
      await this.load();
    } catch (error) {
      this.formError.set(apiMessage(error, 'No se pudo guardar el cliente.'));
    } finally { this.busy.set(false); }
  }

  async deactivate(client: Client): Promise<void> {
    if (this.busy() || !this.openBox() || !window.confirm('¿Desactivar a ' + client.firstName + ' ' + client.lastName + '?')) return;
    this.busy.set(true);
    this.listError.set(null);
    try {
      await firstValueFrom(this.api.deactivate(client.id));
      if (this.edited()?.id === client.id) this.clearForm();
      this.feedback.ok('Cliente desactivado.');
      await this.load();
    } catch (error) {
      this.listError.set(apiMessage(error, 'No se pudo desactivar el cliente.'));
    } finally { this.busy.set(false); }
  }

  async import(fileInput: HTMLInputElement): Promise<void> {
    const file = this.importedFile();
    if (this.busy() || !this.openBox() || !file) return;
    this.busy.set(true);
    this.importError.set(null);
    try {
      const rows = await readCsv(file);
      if (!rows.length || columns.some(field => !(field in rows[0]))) {
        throw new Error('Revisa la fila de encabezados y agrega al menos un cliente.');
      }
      const data = rows.map(({ firstName, lastName, identification, email, phone, address, addressReference }) =>
        ({ firstName, lastName, identification, email, phone, address, addressReference }));
      const result = await firstValueFrom(this.api.importClients(data));
      this.feedback.ok('Importación completada. Clientes registrados: ' + result.imported + '.');
      this.importedFile.set(null);
      fileInput.value = '';
      this.search.reset();
      await this.load();
    } catch (error) {
      this.importError.set(apiMessage(error, error instanceof Error ? error.message : 'No se pudo importar el CSV.'));
    } finally { this.busy.set(false); }
  }
}
