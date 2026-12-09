import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { Incident, IncidentApi, IncidentFilters, Status } from './incident-api';
import { IncidentBoard } from './incident-board';
import { IncidentSession } from './incident-session';

describe('IncidentBoard', () => {
  async function renderChanges(fixture: ComponentFixture<IncidentBoard>) {
    await new Promise<void>((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
    await fixture.whenStable();
  }

  async function render(technician: boolean, status: Status = 'New') {
    const ticket: Incident = {
      id: 'test-incident', code: 'SUP-42', title: 'Incidencia de prueba', clientCompanyId: 'company-test',
      assigneeId: null, version: 3, status,
    };
    const list = vi.fn(async (filters: IncidentFilters) => ({
      items: ticket.status === filters.status ? [{ ...ticket }] : [], nextBefore: null,
    }));
    const change = vi.fn(async (_id: string, _operation: string, body: { status: Status }) => {
      ticket.status = body.status;
      return { version: 4 };
    });
    await TestBed.configureTestingModule({
      imports: [IncidentBoard],
      providers: [
        provideRouter([]),
        { provide: IncidentSession, useValue: { technician: () => technician } },
        { provide: IncidentApi, useValue: { list, change } },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(IncidentBoard);
    fixture.detectChanges();
    await renderChanges(fixture);
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element, list, change };
  }

  it('renders every state and shows read-only cards to the customer', async () => {
    const { element, list, change } = await render(false);
    expect(list.mock.calls.map(([filters]) => filters.status)).toEqual([
      'New', 'InProgress', 'WaitingForRequester', 'Resolved', 'Closed', 'Cancelled',
    ]);
    const columns = element.querySelectorAll('section');
    expect(columns).toHaveLength(6);
    expect(columns[0].textContent).toContain('SUP-42');
    expect(element.querySelector('[aria-label^="Mover"]')).toBeNull();
    expect(change).not.toHaveBeenCalled();
  });

  it('moves a card by button and reloads the affected columns with the updated state', async () => {
    const { fixture, element, change } = await render(true);
    element.querySelector<HTMLButtonElement>('[aria-label="Mover SUP-42 a En curso"]')!.click();
    await renderChanges(fixture);
    expect(change).toHaveBeenCalledWith('test-incident', 'estado', { version: 3, status: 'InProgress', detail: '' });
    expect(element.querySelector('[aria-labelledby="board-New"]')?.textContent).not.toContain('SUP-42');
    expect(element.querySelector('[aria-labelledby="board-InProgress"]')?.textContent).toContain('SUP-42');
  });

  it('waits for the solution before saving a move to Resolved', async () => {
    const { fixture, element, change } = await render(true, 'InProgress');
    element.querySelector<HTMLButtonElement>('[aria-label="Mover SUP-42 a Resuelta"]')!.click();
    await renderChanges(fixture);
    expect(change).not.toHaveBeenCalled();
    const form = element.querySelector<HTMLFormElement>('form')!;
    const submit = form.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(submit.disabled).toBe(true);
    const detail = form.querySelector<HTMLTextAreaElement>('textarea')!;
    detail.value = 'Pasos de la solución';
    detail.dispatchEvent(new Event('input'));
    await renderChanges(fixture);
    submit.click();
    await renderChanges(fixture);
    expect(change).toHaveBeenCalledWith('test-incident', 'estado', {
      version: 3, status: 'Resolved', detail: 'Pasos de la solución',
    });
  });
});
