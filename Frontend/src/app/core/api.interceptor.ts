import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, finalize, throwError } from 'rxjs';
import { Auth } from './auth';
import { Feedback } from './feedback';

export const apiInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) return next(request);
  const auth = inject(Auth);
  const feedback = inject(Feedback);
  const token = auth.token();
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (token) headers['Authorization'] = 'Bearer ' + token;
  feedback.pending.update(count => count + 1);
  return next(request.clone({ setHeaders: headers })).pipe(
    catchError((failure: HttpErrorResponse) => {
      if (failure.status === 401 && token && request.url !== '/api/auth/login') {
        auth.endSession();
      }
      const validationErrors = failure.error?.errors;
      const details = validationErrors && Object.values(validationErrors).flat().join(' ');
      const message = failure.error?.detail || failure.error?.message || details || failure.error?.title;
      const fallback = failure.status === 0 ? 'No se pudo conectar con el servidor.' :
        failure.status === 401 ? 'Revisa tus credenciales o inicia sesión de nuevo.' :
        'La solicitud no se completó (HTTP ' + failure.status + ').';
      feedback.error(typeof message === 'string' ? message : fallback);
      return throwError(() => failure);
    }),
    finalize(() => feedback.pending.update(count => count - 1))
  );
};
