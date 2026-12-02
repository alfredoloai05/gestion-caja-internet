import { Routes } from '@angular/router';
import { roleGuard } from './core/auth';

export const appRoutes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'welcome' },
  { path: 'login', loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'forgot-password', data: { mode: 'forgot' }, loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'reset-password', data: { mode: 'reset' }, loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'welcome', canActivate: [roleGuard], loadChildren: () => import('./overview/welcome.module').then(m => m.WelcomeModule) },
  { path: 'dashboard', canActivate: [roleGuard], data: { roles: ['ADMIN'] }, loadChildren: () => import('./overview/dashboard.module').then(m => m.DashboardModule) },
  { path: 'users', canActivate: [roleGuard], data: { roles: ['ADMIN','GESTOR'] }, loadChildren: () => import('./users/users.module').then(m => m.UsersModule) },
  { path: '', loadChildren: () => import('./operations/operations.module').then(m => m.OperationsModule) },
  { path: '**', redirectTo: 'welcome' }
];
