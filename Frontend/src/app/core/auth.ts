import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, of, tap } from 'rxjs';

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
interface Profile { user: AuthUser; menu: MenuItem[] }
interface LoginResponse extends Profile { token: string }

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
  private http = inject(HttpClient);
  private router = inject(Router);
  readonly user = signal<AuthUser | null>(null);
  readonly menu = signal<MenuItem[]>([]);

  token(): string | null { return sessionStorage.getItem('caja.token'); }

  async restore(): Promise<void> {
    if (!this.token()) return;
    await firstValueFrom(this.http.get<Profile>('/api/auth/me').pipe(
      tap(profile => this.applyProfile(profile)),
      catchError(() => of(null))
    ));
  }

  login(username: string, password: string) {
    return this.http.post<LoginResponse>('/api/auth/login', { username, password }).pipe(
      tap(result => {
        sessionStorage.setItem('caja.token', result.token);
        this.applyProfile(result);
      })
    );
  }

  logout(): void {
    this.http.post('/api/auth/logout', {}).subscribe({ next: () => this.endSession(), error: () => {} });
  }

  endSession(): void {
    sessionStorage.removeItem('caja.token');
    this.user.set(null);
    this.menu.set([]);
    void this.router.navigateByUrl('/login');
  }

  private applyProfile(profile: Profile): void {
    this.user.set(profile.user);
    this.menu.set(profile.menu);
  }
}

export const roleGuard: CanActivateFn = route => {
  const user = inject(Auth).user();
  const router = inject(Router);
  if (!user) return router.parseUrl('/login');
  const allowed = route.data['roles'] as Role[] | undefined;
  return !allowed || allowed.includes(user.role) || router.parseUrl('/welcome');
};
