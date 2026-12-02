import { HttpClient } from '@angular/common/http';
import { Component, NgModule, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { Observable, finalize } from 'rxjs';
import { Auth, AuthUser, Role, passwordPattern, roles, states, usernamePattern } from '../core/auth';
import { readCsv } from '../core/csv';
import { Feedback } from '../core/feedback';

@Component({ standalone: false, templateUrl: './users.component.html' })
export class UsersComponent {
  private http = inject(HttpClient);
  private fb = inject(FormBuilder).nonNullable;
  private feedback = inject(Feedback);
  readonly auth = inject(Auth);
  readonly users = signal<AuthUser[]>([]);
  readonly editing = signal<AuthUser | null>(null);
  readonly busy = signal(false);
  readonly roles = roles;
  readonly states = states;
  readonly form = this.fb.group({
    username: ['', [Validators.required, Validators.pattern(usernamePattern)]],
    role: this.fb.control<Role>('CAJERO', Validators.required),
    identification: ['', [Validators.required, Validators.pattern(/^[0-9]{10,13}$/)]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.pattern(passwordPattern)]]
  });

  constructor() { this.load(); }

  load(): void {
    this.http.get<AuthUser[]>('/api/users').subscribe({ next: users => this.users.set(users), error: () => {} });
  }

  edit(user: AuthUser | null): void {
    this.editing.set(user);
    this.form.reset({ username: user?.username || '', role: user?.role || 'CAJERO',
      identification: user?.identification || '', email: user?.email || '', password: '' });
    if (user) this.form.controls.password.disable();
    else this.form.controls.password.enable();
    document.getElementById('user-editor')?.scrollIntoView({ block: 'start' });
  }

  save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const editing = this.editing();
    const { password, ...details } = this.form.getRawValue();
    const operation = editing ? this.http.put('/api/users/' + editing.id, details)
      : this.http.post('/api/users', { ...details, password });
    this.run(operation, editing ? 'Usuario actualizado.' : this.auth.user()?.role === 'GESTOR'
      ? 'Usuario enviado a aprobación.' : 'Usuario creado.', () => this.edit(null));
  }

  approve(user: AuthUser): void {
    this.run(this.http.post('/api/users/' + user.id + '/approve', {}), 'Usuario aprobado.');
  }

  changeStatus(user: AuthUser, status: string): void {
    if (status && status !== user.status) {
      this.run(this.http.patch('/api/users/' + user.id + '/status', { status }), 'Estado actualizado.');
    }
  }

  remove(user: AuthUser): void {
    if (window.confirm('¿Dar de baja a ' + user.username + '? Perderá el acceso al sistema.')) {
      this.run(this.http.delete('/api/users/' + user.id), 'Usuario dado de baja.');
    }
  }

  async importFile(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    if (!file) return;
    try {
      const rows = await readCsv(file);
      const keys = ['username','password','role','identification','email'];
      if (!keys.every(key => key in rows[0])) throw new Error('Revisa los encabezados de la plantilla de usuarios.');
      this.run(this.http.post('/api/users/import', rows), 'Carga de usuarios completada.');
    } catch (error) { this.feedback.error(error instanceof Error ? error.message : 'No se pudo leer el archivo.'); }
    finally { input.value = ''; }
  }

  private run(request: Observable<unknown>, success: string, after?: () => void): void {
    if (this.busy()) return;
    this.busy.set(true);
    request.pipe(finalize(() => this.busy.set(false))).subscribe({
      next: () => { after?.(); this.feedback.ok(success); this.load(); },
      error: () => this.load()
    });
  }
}

@NgModule({ declarations: [UsersComponent], imports: [FormsModule, ReactiveFormsModule, RouterModule.forChild([{ path: '', component: UsersComponent }])] })
export class UsersModule {}
