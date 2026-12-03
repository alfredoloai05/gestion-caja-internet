import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { Feedback } from '../core/feedback';
import { DashboardComponent, DashboardModule } from './dashboard.module';

describe('Panel de indicadores', () => {
  it('muestra un fallo de lectura en el panel y reintenta con el período seleccionado', () => {
    TestBed.configureTestingModule({
      imports: [DashboardModule],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(DashboardComponent);
    const result = { activeSessions: 12, inactiveSessions: 0, blockedUsers: 0, boxes: [], cashiers: [], managers: [] };
    const firstRead = http.expectOne(request => request.url === '/api/dashboard');
    firstRead.flush(result);
    fixture.detectChanges();

    fixture.componentInstance.from = '2026-01-01';
    fixture.componentInstance.to = '2026-01-10';
    fixture.componentInstance.load();
    const filter = '/api/dashboard?from=2026-01-01&to=2026-01-10';
    http.expectOne(filter).flush({}, { status: 502, statusText: 'Bad Gateway' });
    fixture.detectChanges();

    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('[role="alert"]')?.textContent).toContain('cargar los indicadores');
    expect(TestBed.inject(Feedback).message()).toBeNull();
    const retry = Array.from(host.querySelectorAll('button')).find(button => button.textContent?.trim() === 'Reintentar');
    expect(retry).toBeDefined();
    retry!.click();
    http.expectOne(filter).flush({ ...result, activeSessions: 20 });
    fixture.detectChanges();
    expect(host.querySelector('[role="alert"]')).toBeNull();
    expect(host.textContent).toContain('20');
    http.verify();
  });
});
