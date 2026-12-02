import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, Validators } from '@angular/forms';
import { firstValueFrom, forkJoin } from 'rxjs';
import { readCsv } from '../core/csv';
import { Feedback } from '../core/feedback';
import { Box, Client } from './operations.models';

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
  private readonly api = inject(HttpClient);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly feedback = inject(Feedback);
  readonly clients = signal<Client[]>([]);
  readonly boxes = signal<Box[]>([]);
  readonly openBox = computed(() => this.boxes().find(b => b.active && b.ownedBySession));
  readonly busy = signal(false);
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
    const params: Record<string, string> = {};
    if (this.search.value.trim()) params['identification'] = this.search.value.trim();
    const data = await firstValueFrom(forkJoin({
      clients: this.api.get<Client[]>('/api/clients', { params }),
      boxes: this.api.get<Box[]>('/api/boxes'),
    }));
    this.clients.set(data.clients);
    this.boxes.set(data.boxes);
  }

  async refresh(): Promise<void> {
    if (this.busy() || this.search.invalid) return;
    this.busy.set(true);
    try { await this.load(); } catch {}
    finally { this.busy.set(false); }
  }

  clearSearch(): void { this.search.reset(); void this.refresh(); }

  edit(client: Client): void {
    this.edited.set(client);
    this.form.patchValue(client);
    this.form.markAsUntouched();
    document.getElementById('client-form-title')?.focus();
  }

  clearForm(): void { this.edited.set(null); this.form.reset(); }

  async save(): Promise<void> {
    if (this.busy() || !this.openBox()) return;
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const id = this.edited()?.id;
    const data = this.form.getRawValue();
    this.busy.set(true);
    try {
      await firstValueFrom(id ? this.api.put('/api/clients/' + id, data) : this.api.post('/api/clients', data));
      this.feedback.ok(id ? 'Cliente actualizado.' : 'Cliente registrado. Puede definir su contraseña con el correo registrado en Recuperar acceso.');
      this.lastCreatedIdentification.set(data.identification);
      this.clearForm();
      this.search.setValue(data.identification);
      await this.load();
    } catch {}
    finally { this.busy.set(false); }
  }

  async deactivate(client: Client): Promise<void> {
    if (this.busy() || !this.openBox() || !window.confirm('¿Desactivar a ' + client.firstName + ' ' + client.lastName + '?')) return;
    this.busy.set(true);
    try {
      await firstValueFrom(this.api.delete('/api/clients/' + client.id));
      if (this.edited()?.id === client.id) this.clearForm();
      this.feedback.ok('Cliente desactivado.');
      await this.load();
    } catch {}
    finally { this.busy.set(false); }
  }

  async import(fileInput: HTMLInputElement): Promise<void> {
    const file = this.importedFile();
    if (this.busy() || !this.openBox() || !file) return;
    this.busy.set(true);
    try {
      const rows = await readCsv(file);
      if (!rows.length || columns.some(field => !(field in rows[0]))) {
        throw new Error('Revisa la fila de encabezados y agrega al menos un cliente.');
      }
      const data = rows.map(row => Object.fromEntries(columns.map(field => [field, row[field]])));
      await firstValueFrom(this.api.post('/api/clients/import', data));
      this.feedback.ok('Importación completada. Clientes registrados: ' + data.length + '.');
      this.importedFile.set(null);
      fileInput.value = '';
      this.search.reset();
      await this.load();
    } catch (err) {
      if (!(err instanceof HttpErrorResponse)) this.feedback.error(err instanceof Error ? err.message : 'No se pudo leer el CSV.');
    } finally { this.busy.set(false); }
  }
}
