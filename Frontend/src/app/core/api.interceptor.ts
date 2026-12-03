import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, defer, finalize, throwError } from 'rxjs';
import { Auth } from './auth';
import { Feedback } from './feedback';

export const apiInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) return next(request);
  const auth = inject(Auth);
  const feedback = inject(Feedback);
  const publicRequest = ['/api/auth/login', '/api/auth/forgot-password', '/api/auth/reset-password'].includes(request.url);
  const profileRequest = request.url === '/api/auth/me';

  return defer(() => {
    const token = publicRequest ? null : auth.token();
    const headers: Record<string, string> = { Accept: 'application/json' };
    if (token) headers['Authorization'] = 'Bearer ' + token;
    if (!profileRequest) feedback.pending.update(count => count + 1);

    return next(request.clone({ setHeaders: headers })).pipe(
      catchError((failure: HttpErrorResponse) => {
        if (token && !profileRequest && auth.token() === token) {
          if (failure.status === 401) auth.invalidate(token);
          if (failure.status === 403) void auth.refresh();
        }
        return throwError(() => failure);
      }),
      finalize(() => { if (!profileRequest) feedback.pending.update(count => count - 1); })
    );
  });
};
