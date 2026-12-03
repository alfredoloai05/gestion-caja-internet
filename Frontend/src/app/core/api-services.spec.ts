import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, RouterStateSnapshot } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { CashApi } from '../operations/cash.api';
import { ClientsApi } from '../operations/clients.api';
import { MenuApi } from '../menu/menu.api';
import { apiInterceptor } from './api.interceptor';
import { apiMessage } from './api-message';
import { Auth } from './auth';
import { AuthApi } from './auth.api';
import { Feedback } from './feedback';
import { permissionGuard } from './permission.guard';

describe('Servicios HTTP Angular', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([apiInterceptor])), provideHttpClientTesting()]
    });
    http = TestBed.inject(HttpTestingController);
    sessionStorage.clear();
  });

  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });

  it('envía una sustitución tipada con su turno y servicio, sin repetir un envío fallido', async () => {
    sessionStorage.setItem('caja.token', 'token-prueba');
    const result = firstValueFrom(TestBed.inject(CashApi).replace(14, 22, 5));
    const request = http.expectOne({ url: '/api/contracts/14/replace', method: 'POST' });
    expect(request.request.body).toEqual({ turnId: 22, serviceId: 5 });
    expect(request.request.headers.get('Authorization')).toBe('Bearer token-prueba');
    request.flush({ message: 'El turno ya fue procesado.' }, { status: 409, statusText: 'Conflict' });
    await expect(result).rejects.toMatchObject({ status: 409 });
    http.expectNone('/api/contracts/14/replace');
    expect(TestBed.inject(Feedback).pending()).toBe(0);
  });

  it('filtra clientes por identificación conservando sus ceros iniciales', async () => {
    const result = firstValueFrom(TestBed.inject(ClientsApi).list('0990111122'));
    http.expectOne({ url: '/api/clients?identification=0990111122', method: 'GET' }).flush([]);
    await expect(result).resolves.toEqual([]);
  });

  it('mantiene pública la recuperación incluso si la pestaña tiene un token', async () => {
    sessionStorage.setItem('caja.token', 'token-prueba');
    const response = firstValueFrom(TestBed.inject(AuthApi).recover('cuenta123'));
    const request = http.expectOne({ url: '/api/auth/forgot-password', method: 'POST' });
    expect(request.request.headers.has('Authorization')).toBe(false);
    expect(request.request.body).toEqual({ username: 'cuenta123' });
    request.flush({ message: 'Solicitud recibida.' });
    await response;
  });

  it('envía y recibe la configuración de una opción del menú', async () => {
    const option = { path: '/dashboard', label: 'Indicadores', position: 2, active: false };
    const response = firstValueFrom(TestBed.inject(MenuApi).update('ADMIN', option));
    const request = http.expectOne({ url: '/api/admin/menu/ADMIN', method: 'PUT' });
    expect(request.request.body).toEqual(option);
    request.flush({ role: 'ADMIN', ...option });
    await expect(response).resolves.toEqual({ role: 'ADMIN', ...option });
  });

  it('actualiza los permisos ante un 403 conservando el token y el error de la HTTP original', async () => {
    sessionStorage.setItem('caja.token', 'token-prueba');
    const auth = TestBed.inject(Auth);
    const profile = { user: { id: 1, role: 'ADMIN' }, permissions: ['/dashboard'], menu: [{ path: '/dashboard', label: 'Indicadores' }] };
    const initial = auth.refresh();
    http.expectOne('/api/auth/me').flush(profile);
    await initial;
    expect(auth.permits('/dashboard')).toBe(true);

    const result = firstValueFrom(TestBed.inject(HttpClient).get('/api/dashboard'));
    const denied = expect(result).rejects.toMatchObject({ status: 403 });
    http.expectOne('/api/dashboard').flush({}, { status: 403, statusText: 'Forbidden' });
    const refreshed = auth.refresh();
    http.expectOne('/api/auth/me').flush({ ...profile, permissions: [], menu: [] });
    await refreshed;
    await denied;
    expect(auth.token()).toBe('token-prueba');
    expect(auth.permits('/dashboard')).toBe(false);
    expect(auth.menu()).toEqual([]);
  });

  it('presenta validaciones de negocio y mensajes locales para errores de red o servidor', () => {
    const fallback = 'No se pudo guardar.';
    expect(apiMessage(new HttpErrorResponse({ status: 409, error: { message: 'Ya existe.' } }), fallback)).toBe('Ya existe.');
    expect(apiMessage(new HttpErrorResponse({ status: 0 }), fallback)).toContain('Revisa la conexión');
    expect(apiMessage(new HttpErrorResponse({ status: 500, error: { detail: 'detalle interno' } }), fallback)).toBe(
      'No se pudo guardar. El servidor no pudo completar la solicitud.'
    );
  });

  it('consulta el perfil al abrir Indicadores y respeta la revocación y restauración con el mismo token', async () => {
    const route = { data: { permission: '/dashboard' } } as unknown as ActivatedRouteSnapshot;
    const state = { url: '/dashboard' } as RouterStateSnapshot;
    const direct = () => TestBed.runInInjectionContext(() => permissionGuard(route, state));
    expect(String(await direct())).toBe('/login');

    sessionStorage.setItem('caja.token', 'token-prueba');
    const user = { id: 1, role: 'ADMIN' };
    const denied = direct();
    const read = http.expectOne('/api/auth/me');
    expect(read.request.headers.get('Authorization')).toBe('Bearer token-prueba');
    read.flush({ user, menu: [], permissions: ['/welcome'] });
    expect(String(await denied)).toBe('/welcome');

    const restored = direct();
    http.expectOne('/api/auth/me').flush({ user, menu: [], permissions: ['/welcome', '/dashboard'] });
    expect(await restored).toBe(true);
    expect(TestBed.inject(Auth).token()).toBe('token-prueba');
  });
});
