import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { apiMessage } from '../core/api-message';
import { Auth, Role, roles } from '../core/auth';
import { Feedback } from '../core/feedback';
import { ScreenErrorComponent } from '../core/screen-error.component';
import { MenuApi, MenuEntry } from './menu.api';

@Component({
  imports: [ReactiveFormsModule, ScreenErrorComponent],
  templateUrl: './menu.component.html'
})
export class MenuComponent implements OnInit {
  private readonly api = inject(MenuApi);
  private readonly auth = inject(Auth);
  private readonly feedback = inject(Feedback);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly roles = roles;
  readonly roleOptions: Role[] = ['ADMIN', 'GESTOR', 'CAJERO', 'CLIENTE'];
  readonly roleFilter = this.fb.control<Role>('ADMIN');
  readonly entries = signal<MenuEntry[]>([]);
  readonly editing = signal<MenuEntry | null>(null);
  readonly busy = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly saveError = signal<string | null>(null);
  readonly form = this.fb.group({
    label: ['', [Validators.required, Validators.maxLength(80)]],
    position: [1, [Validators.required, Validators.min(1)]],
    active: [true]
  });

  ngOnInit(): void { void this.load(); }

  get currentEntries(): MenuEntry[] {
    return this.entries().filter(entry => entry.role === this.roleFilter.value)
      .sort((first, second) => first.position - second.position || first.path.localeCompare(second.path));
  }

  async load(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.loadError.set(null);
    try {
      this.entries.set(await firstValueFrom(this.api.list()));
    } catch (error) {
      this.loadError.set(apiMessage(error, 'No se pudo cargar la configuración del menú.'));
    } finally {
      this.busy.set(false);
    }
  }

  edit(entry: MenuEntry | null): void {
    this.editing.set(entry);
    this.saveError.set(null);
    if (!entry) return;
    this.form.reset(entry);
    if (entry.role === 'ADMIN' && entry.path === '/menu') this.form.controls.active.disable();
    else this.form.controls.active.enable();
  }

  async save(): Promise<void> {
    const entry = this.editing();
    if (!entry || this.busy()) return;
    const input = this.form.getRawValue();
    if (this.form.invalid || !input.label.trim() || !Number.isInteger(input.position)) {
      this.form.markAllAsTouched();
      this.saveError.set('Ingresa un nombre y una posición entera mayor o igual a uno.');
      return;
    }
    this.busy.set(true);
    this.saveError.set(null);
    try {
      const updated = await firstValueFrom(this.api.update(entry.role, { path: entry.path, ...input }));
      this.entries.update(list => list.map(item => item.role === entry.role && item.path === entry.path ? updated : item));
      this.edit(null);
      this.feedback.ok('Opción de menú actualizada.');
      await this.auth.refresh();
    } catch (error) {
      this.saveError.set(apiMessage(error, 'No se pudo guardar la opción de menú.'));
    } finally {
      this.busy.set(false);
    }
  }
}
