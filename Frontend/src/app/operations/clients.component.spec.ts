import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { ClientsComponent } from './clients.component';
import { OperationsModule } from './operations.module';

describe('Formulario de clientes', () => {
  it('conserva la ficha y muestra el conflicto junto al formulario cuando falla el alta', async () => {
    TestBed.configureTestingModule({
      imports: [OperationsModule],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()]
    });
    const fixture = TestBed.createComponent(ClientsComponent);
    const http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();

    http.expectOne('/api/clients').flush([]);
    http.expectOne('/api/boxes').flush([{ id: 1, name: 'Caja', active: true, ownedBySession: true, cashierIds: [], operatorId: 1 }]);
    await fixture.whenStable();
    const client = {
      firstName: 'Andrea',
      lastName: 'Ejemplo',
      identification: '0990000001',
      email: 'demo@example.test',
      phone: '0990000001',
      address: 'Calle Principal de Prueba',
      addressReference: 'Junto a la ventanilla principal',
      active: true,
    };
    fixture.componentInstance.form.setValue(client);
    const saving = fixture.componentInstance.save();
    const request = http.expectOne({ url: '/api/clients', method: 'POST' });
    expect(request.request.body).toEqual(client);
    request.flush({ message: 'La identificación ya existe.' }, { status: 409, statusText: 'Conflict' });
    await saving;
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('#client-form-title + form [role="alert"]')?.textContent).toContain('La identificación ya existe.');
    expect(fixture.componentInstance.form.getRawValue()).toEqual(client);
    http.expectNone(request => request.method === 'POST');
    http.verify();
  });
});
