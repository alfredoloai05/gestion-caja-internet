import { bootstrapApplication } from '@angular/platform-browser';
import { inject, provideAppInitializer, provideZoneChangeDetection } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ShellComponent } from './app/shell.component';
import { appRoutes } from './app/app.routes';
import { Auth } from './app/core/auth';
import { apiInterceptor } from './app/core/api.interceptor';

bootstrapApplication(ShellComponent, {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideHttpClient(withInterceptors([apiInterceptor])),
    provideRouter(appRoutes),
    provideAppInitializer(() => inject(Auth).restore())
  ]
}).catch(error => console.error('Error de inicio', error));
