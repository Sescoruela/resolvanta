import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Location } from '@angular/common';
import { provideRouter, Router } from '@angular/router';
import { App } from './app';
import { routes } from './app.routes';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter(routes)],
    }).compileComponents();
  });

  it('renders the Resolvanta home', async () => {
    const fixture = TestBed.createComponent(App);
    await TestBed.inject(Router).navigateByUrl('/');
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toBe('Resolvanta');
  });

  it('renders access and password recovery routes', async () => {
    const fixture = TestBed.createComponent(App);
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/acceder');
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toBe('Acceder');
    await router.navigateByUrl('/recuperar');
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toBe('Recuperar contraseña');
  });

  it('uses the company returned by the authenticated account', async () => {
    const fixture = TestBed.createComponent(App);
    const http = TestBed.inject(HttpTestingController);
    const companyId = '00000000-0000-0000-0000-000000000001';
    await TestBed.inject(Router).navigateByUrl('/cuenta');
    fixture.detectChanges();
    http.expectOne('/api/auth/session').flush({
      name: 'Usuario de prueba', email: 'cliente@example.test', roles: ['Client'], clientCompanyId: companyId,
    });
    await Promise.resolve();
    http.expectOne(`/api/clientes/${companyId}`).flush({ id: companyId, name: 'Empresa ficticia' });
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Empresa ficticia');
    http.verify();
  });

  it('uses the invitation fragment for activation and removes it from the visible URL', async () => {
    const fixture = TestBed.createComponent(App);
    const router = TestBed.inject(Router);
    const http = TestBed.inject(HttpTestingController);
    const id = '00000000-0000-0000-0000-000000000001';
    const fixtureToken = crypto.randomUUID();
    await router.navigateByUrl('/activar#id=' + id + '&token=' + fixtureToken);
    await fixture.whenStable();
    expect(TestBed.inject(Location).path(true)).toBe('/activar');

    const element = fixture.nativeElement as HTMLElement;
    const password = element.querySelector<HTMLInputElement>('#password')!;
    password.value = 'Aa1!' + crypto.randomUUID();
    password.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    element.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));

    http.expectOne('/api/auth/csrf').flush(null, { status: 204, statusText: 'No Content' });
    await Promise.resolve();
    const request = http.expectOne('/api/auth/activar');
    expect(request.request.body).toEqual({ id, token: fixtureToken, password: password.value });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();
    expect(router.url).toBe('/acceder');
    http.verify();
  });
});
