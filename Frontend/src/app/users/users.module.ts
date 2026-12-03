import { Component, NgModule, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { firstValueFrom, Observable } from 'rxjs';
import { apiMessage } from '../core/api-message';
import { Auth, AuthUser, passwordPattern, roles, states, usernamePattern } from '../core/auth';
import { readCsv } from '../core/csv';
import { Feedback } from '../core/feedback';
import { ScreenErrorComponent } from '../core/screen-error.component';
import { StaffInput, StaffRole, staffStatuses, UsersApi } from './users.api';

@Component({ standalone: false, templateUrl: './users.component.html' })
export class UsersComponent {
  private readonly api = inject(UsersApi);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly feedback = inject(Feedback);
  readonly auth = inject(Auth);
  readonly users = signal<AuthUser[]>([]);
  readonly editing = signal<AuthUser | null>(null);
  readonly busy = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly formError = signal<string | null>(null);
  readonly tableError = signal<string | null>(null);
  readonly importError = signal<string | null>(null);
  readonly selectedFile = signal<File | null>(null);
  readonly roles = roles;
  readonly states = states;
  readonly staffStatuses = staffStatuses;
  readonly form = this.fb.group({
    username: ['', [Validators.required, Validators.pattern(usernamePattern)]],
    role: this.fb.control<StaffRole>('CAJERO', Validators.required),
    identification: ['', [Validators.required, Validators.pattern(/^[0-9]{10,13}$/)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.pattern(passwordPattern)]]
  });

  constructor() { void this.load(); }

  async load(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    try { await this.readUsers(); }
    finally { this.busy.set(false); }
  }

  private async readUsers(): Promise<void> {
    this.loadError.set(null);
    try {
      this.users.set(await firstValueFrom(this.api.list()));
    } catch (error) {
      this.loadError.set(apiMessage(error, 'No se pudo cargar la lista de usuarios.'));
    }
  }

  edit(user: AuthUser | null): void {
    const role = user?.role ?? 'CAJERO';
    if (role !== 'CAJERO' && role !== 'GESTOR') return;
    this.editing.set(user);
    this.formError.set(null);
    this.form.reset({ username: user?.username ?? '', role,
      identification: user?.identification ?? '', email: user?.email ?? '', password: '' });
    if (user) this.form.controls.password.disable();
    else this.form.controls.password.enable();
    document.getElementById('user-editor')?.scrollIntoView({ block: 'start' });
  }

  save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const editing = this.editing();
    const { password, ...details } = this.form.getRawValue();
    const operation = editing ? this.api.update(editing.id, details) : this.api.create({ ...details, password });
    const message = editing ? 'Usuario actualizado.' : this.auth.user()?.role === 'GESTOR'
      ? 'Usuario enviado a aprobación.' : 'Usuario creado.';
    void this.run(operation, message, this.formError, 'No se pudo guardar el usuario.', () => this.edit(null));
  }

  approve(user: AuthUser): void {
    void this.run(this.api.approve(user.id), 'Usuario aprobado.', this.tableError, 'No se pudo aprobar el usuario.');
  }

  changeStatus(user: AuthUser, value: string): void {
    const status = staffStatuses.find(item => item === value);
    if (status && status !== user.status) {
      void this.run(this.api.changeStatus(user.id, status), 'Estado actualizado.', this.tableError,
        'No se pudo actualizar el estado del usuario.');
    }
  }

  remove(user: AuthUser): void {
    if (window.confirm('¿Dar de baja a ' + user.username + '? Perderá el acceso al sistema.')) {
      void this.run(this.api.remove(user.id), 'Usuario dado de baja.', this.tableError, 'No se pudo dar de baja al usuario.');
    }
  }

  async importFile(input: HTMLInputElement): Promise<void> {
    const file = this.selectedFile();
    if (!file || this.busy()) return;
    this.importError.set(null);
    this.busy.set(true);
    try {
      const rows = await readCsv(file);
      const keys = ['username', 'password', 'role', 'identification', 'email'];
      if (!rows.length || !keys.every(key => key in rows[0])) {
        this.importError.set('Revisa los encabezados de la plantilla de usuarios.');
        return;
      }
      const data: StaffInput[] = [];
      for (const [index, row] of rows.entries()) {
        const { username, password, role, identification, email } = row;
        if (role !== 'CAJERO' && role !== 'GESTOR') {
          this.importError.set('Revisa el rol en la fila ' + (index + 2) + '. Usa CAJERO o GESTOR.');
          return;
        }
        data.push({ username, password, role, identification, email });
      }
      await firstValueFrom(this.api.importUsers(data));
      this.feedback.ok('Carga de usuarios completada.');
      input.value = '';
      this.selectedFile.set(null);
      await this.readUsers();
    } catch (error) {
      this.importError.set(apiMessage(error, error instanceof Error ? error.message : 'No se pudo importar el archivo.'));
    } finally {
      this.busy.set(false);
    }
  }

  private async run(request: Observable<unknown>, success: string,
    errorState: typeof this.formError, failure: string, after?: () => void): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    errorState.set(null);
    try {
      await firstValueFrom(request);
      after?.();
      this.feedback.ok(success);
      await this.readUsers();
    } catch (error) {
      errorState.set(apiMessage(error, failure));
    } finally {
      this.busy.set(false);
    }
  }
}

@NgModule({
  declarations: [UsersComponent],
  imports: [FormsModule, ReactiveFormsModule, ScreenErrorComponent, RouterModule.forChild([{ path: '', component: UsersComponent }])]
})
export class UsersModule {}
