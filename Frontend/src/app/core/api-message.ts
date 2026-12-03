import { HttpErrorResponse } from '@angular/common/http';

export function apiMessage(error: unknown, action: string): string {
  if (!(error instanceof HttpErrorResponse)) return action;
  if (error.status === 0) return action + ' Revisa la conexión con el servidor.';
  if (error.status >= 500) return action + ' El servidor no pudo completar la solicitud.';
  const body: unknown = error.error;
  if (body && typeof body === 'object') {
    for (const key of ['message', 'detail'] as const) {
      const value = (body as Record<string, unknown>)[key];
      if (typeof value === 'string' && value.trim()) return value;
    }
    const errors = (body as Record<string, unknown>)['errors'];
    if (errors && typeof errors === 'object') {
      const messages = Object.values(errors).flat().filter(value => typeof value === 'string');
      if (messages.length) return messages.join(' ');
    }
  }
  if (error.status === 403) return action + ' Tu sesión no tiene permiso para esta acción.';
  if (error.status === 401) return action + ' Revisa tus credenciales o inicia sesión de nuevo.';
  if (error.status === 429) return action + ' Espera un momento y vuelve a intentarlo.';
  return action + ' (HTTP ' + error.status + ').';
}
