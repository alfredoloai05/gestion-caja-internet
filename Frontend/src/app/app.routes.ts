import { Routes } from '@angular/router';
import { permissionGuard } from './core/permission.guard';

export const appRoutes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'welcome' },
  { path: 'login', loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'forgot-password', data: { mode: 'forgot' }, loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'reset-password', data: { mode: 'reset' }, loadChildren: () => import('./access/access.module').then(m => m.AccessModule) },
  { path: 'acceso', loadComponent: () => import('./access/access-status.component').then(m => m.AccessStatusComponent) },
  { path: 'welcome', canActivate: [permissionGuard], data: { permission: '/welcome' }, loadChildren: () => import('./overview/welcome.module').then(m => m.WelcomeModule) },
  { path: 'dashboard', canActivate: [permissionGuard], data: { permission: '/dashboard' }, loadChildren: () => import('./overview/dashboard.module').then(m => m.DashboardModule) },
  { path: 'users', canActivate: [permissionGuard], data: { permission: '/users' }, loadChildren: () => import('./users/users.module').then(m => m.UsersModule) },
  { path: 'menu', canActivate: [permissionGuard], data: { permission: '/menu' }, loadComponent: () => import('./menu/menu.component').then(m => m.MenuComponent) },
  { path: '', loadChildren: () => import('./operations/operations.module').then(m => m.OperationsModule) },
  { path: '**', redirectTo: 'welcome' }
];
