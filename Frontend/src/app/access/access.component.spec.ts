import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { AccessComponent, AccessModule } from './access.module';

describe('Inicio de sesión', () => {
  it('mantiene el formulario en pantalla y muestra el error en el formulario al fallar', () => {
    TestBed.configureTestingModule({
      imports: [AccessModule],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()]
    });
    const fixture = TestBed.createComponent(AccessComponent);
    const access = fixture.componentInstance;
    const http = TestBed.inject(HttpTestingController);
    access.username.setValue('cuentaprueba1');
    access.password.setValue('Temporal1');
    fixture.detectChanges();

    access.submit();
    http.expectOne({ url: '/api/auth/login', method: 'POST' }).flush({ message: 'Revisa tus credenciales.' },
      { status: 401, statusText: 'Unauthorized' });
    fixture.detectChanges();
    expect(access.username.value).toBe('cuentaprueba1');
    expect(access.password.value).toBe('Temporal1');
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('form [role="alert"]')?.textContent).toContain('Revisa tus credenciales.');
    expect(access.busy()).toBe(false);
    http.verify();
  });
});
