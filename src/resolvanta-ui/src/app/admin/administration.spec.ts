import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { IncidentSession } from '../incidents/incident-session';
import { AdminApi } from './admin-api';
import { Administration } from './administration';

async function renderChanges(fixture: ComponentFixture<Administration>) {
  await new Promise<void>((resolve) => setTimeout(resolve, 0));
  fixture.detectChanges();
  await fixture.whenStable();
}

async function setup(admin: boolean) {
  const company = { id: 'company-1', name: 'Acme', isActive: true };
  const companies = vi.fn(async () => ({ items: [company], nextOffset: null }));
  const setCompanyState = vi.fn(async (_id: string, active: boolean) => {
    company.isActive = active;
  });

  await TestBed.configureTestingModule({
    imports: [Administration],
    providers: [
      provideRouter([]),
      { provide: IncidentSession, useValue: { admin: () => admin } },
      { provide: AdminApi, useValue: { companies, setCompanyState } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(Administration);
  fixture.detectChanges();
  await renderChanges(fixture);
  return { fixture, companies, setCompanyState, element: fixture.nativeElement as HTMLElement };
}

describe('Administration', () => {
  it('keeps administrative data and actions out of the portal for other roles', async () => {
    const { element, companies } = await setup(false);
    expect(companies).not.toHaveBeenCalled();
    expect(element.querySelector('nav')).toBeNull();
    expect(element.textContent).toContain('administradores de la instalación');
  });

  it('confirms company deactivation before changing its state', async () => {
    const { fixture, element, setCompanyState } = await setup(true);

    element.querySelector<HTMLButtonElement>('.admin-rows button')!.click();
    await renderChanges(fixture);
    expect(setCompanyState).not.toHaveBeenCalled();

    const confirmation = element.querySelector('[aria-label="Confirmar cambio"]')!;
    expect(confirmation.textContent).toContain('Desactivar Acme y cerrar sus sesiones');
    confirmation.querySelector('button')!.click();
    await renderChanges(fixture);

    expect(setCompanyState).toHaveBeenCalledExactlyOnceWith('company-1', false);
    expect(element.querySelector('.admin-rows button')?.textContent?.trim()).toBe('Reactivar');
  });
});
