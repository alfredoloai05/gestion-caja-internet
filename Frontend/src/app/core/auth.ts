import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, tap } from 'rxjs';
import { AuthApi } from './auth.api';

export type Role = 'ADMIN' | 'GESTOR' | 'CAJERO' | 'CLIENTE';
export interface AuthUser {
  id: number;
  username: string;
  role: Role;
  status: string;
  identification: string;
  email: string;
  createdBy?: number | null;
}
export interface MenuItem { path: string; label: string }
export interface Profile { user: AuthUser; menu: MenuItem[]; permissions: string[] }
type ProfileStatus = 'active' | 'anonymous' | 'unavailable';

export const roles: Record<Role, string> = {
  ADMIN: 'Administrador', GESTOR: 'Gestor', CAJERO: 'Cajero', CLIENTE: 'Cliente'
};
export const states: Record<string, string> = {
  ACTIVE: 'Activo', INACTIVE: 'Inactivo', BLOCKED: 'Bloqueado', PENDING: 'Pendiente', DELETED: 'Eliminado'
};
export const usernamePattern = /^(?=.*[A-Za-z])(?=.*[0-9])[A-Za-z0-9]{8,20}$/;
export const passwordPattern = /^(?=.*[A-Z])(?=.*[0-9]).{8,30}$/;

@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly api = inject(AuthApi);
  private readonly router = inject(Router);
  private readonly profile = signal<Profile | null>(null);
  private pendingProfile?: { token: string; result: Promise<ProfileStatus> };
  readonly user = computed(() => this.profile()?.user ?? null);
  readonly menu = computed(() => this.profile()?.menu ?? []);

  token(): string | null { return sessionStorage.getItem('caja.token'); }
  permits(path: string): boolean { return this.profile()?.permissions?.includes(path) ?? false; }
  landing(): string { return this.permits('/welcome') ? '/welcome' : '/acceso'; }

  refresh(): Promise<ProfileStatus> {
    const token = this.token();
    if (!token) return Promise.resolve('anonymous');
    if (this.pendingProfile?.token === token) return this.pendingProfile.result;
    const result = this.loadProfile(token).finally(() => {
      if (this.pendingProfile?.result === result) this.pendingProfile = undefined;
    });
    this.pendingProfile = { token, result };
    return result;
  }

  private async loadProfile(token: string): Promise<ProfileStatus> {
    try {
      const profile = await firstValueFrom(this.api.profile());
      if (token !== this.token()) return this.user() ? 'active' : 'anonymous';
      this.profile.set(profile);
      return 'active';
    } catch (error) {
      if (token !== this.token()) return this.user() ? 'active' : 'anonymous';
      if (error instanceof HttpErrorResponse && error.status === 401) {
        this.invalidate(token);
        return 'anonymous';
      }
      return 'unavailable';
    }
  }

  login(username: string, password: string) {
    return this.api.login(username, password).pipe(
      tap(({ token, ...profile }) => {
        sessionStorage.setItem('caja.token', token);
        this.profile.set(profile);
      })
    );
  }

  logout() {
    const token = this.token();
    return this.api.logout().pipe(tap(() => {
      if (token) this.invalidate(token);
    }));
  }

  invalidate(token: string): void {
    if (this.token() !== token) return;
    const wasAuthenticated = !!this.user();
    sessionStorage.removeItem('caja.token');
    this.profile.set(null);
    if (wasAuthenticated) void this.router.navigateByUrl('/login');
  }
}
