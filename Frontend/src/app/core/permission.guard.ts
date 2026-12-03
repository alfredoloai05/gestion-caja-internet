import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Auth } from './auth';

export const permissionGuard: CanActivateFn = async (route, state) => {
  const auth = inject(Auth);
  const router = inject(Router);
  const status = await auth.refresh();
  if (status === 'anonymous') return router.parseUrl('/login');
  if (status === 'unavailable') {
    return router.createUrlTree(['/acceso'], { queryParams: { volver: state.url } });
  }
  const permission = route.data['permission'] as string;
  return auth.permits(permission) || router.parseUrl(auth.landing());
};
