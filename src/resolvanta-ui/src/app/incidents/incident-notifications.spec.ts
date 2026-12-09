import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { IncidentApi, IncidentNotification, IncidentSummary as Summary } from './incident-api';
import { IncidentNotifications } from './incident-notifications';
import { IncidentSession } from './incident-session';
import { IncidentSummary } from './incident-summary';

async function renderChanges<T>(fixture: ComponentFixture<T>) {
  await new Promise<void>((resolve) => setTimeout(resolve, 0));
  fixture.detectChanges();
  await fixture.whenStable();
}

describe('Incident notifications and summary', () => {
  it('marks a notice as read and refreshes the unread count', async () => {
    const item: IncidentNotification = {
      id: 'notice-1', incidentId: 'incident-1', code: 'SUP-42', kind: 'StatusChanged', status: 'Resolved',
      createdAt: '2026-01-02T10:00:00Z', readAt: null,
    };
    const notifications = vi.fn(async () => ({ items: [item], nextBefore: null }));
    const refreshUnread = vi.fn(async () => {});
    const markNotificationRead = vi.fn(async () => {});
    await TestBed.configureTestingModule({
      imports: [IncidentNotifications],
      providers: [
        provideRouter([]),
        { provide: IncidentApi, useValue: { notifications, markNotificationRead } },
        { provide: IncidentSession, useValue: { unreadNotifications: signal(1), refreshUnread } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(IncidentNotifications);
    fixture.detectChanges();
    await renderChanges(fixture);

    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('Estado actualizado a Resuelta');
    expect(refreshUnread).toHaveBeenCalledTimes(1);
    element.querySelector<HTMLButtonElement>('[aria-label="Marcar como leído el aviso de SUP-42"]')!.click();
    await renderChanges(fixture);
    expect(markNotificationRead).toHaveBeenCalledWith(item.id);
    expect(refreshUnread).toHaveBeenCalledTimes(2);
    expect(element.querySelector('li')?.textContent).toContain('Leído');
    expect(element.querySelector('[aria-label^="Marcar como leído"]')).toBeNull();
  });

  it('shows duration samples and hides the timing section when the API gives only counts', async () => {
    const data: Summary = {
      states: [{ status: 'Resolved', count: 2 }],
      times: { resolution: { sample: 2, averageSeconds: 7200 }, closure: { sample: 0, averageSeconds: null } },
    };
    const summary = vi.fn(async () => data);
    await TestBed.configureTestingModule({
      imports: [IncidentSummary],
      providers: [{ provide: IncidentApi, useValue: { summary } }, provideRouter([])],
    }).compileComponents();

    const fixture = TestBed.createComponent(IncidentSummary);
    fixture.detectChanges();
    await renderChanges(fixture);
    const element = fixture.nativeElement as HTMLElement;
    expect(element.textContent).toContain('2 horas');
    expect(element.textContent).toContain('2 incidencias');
    expect(element.textContent).toContain('Sin incidencias con fecha de cierre');

    data.times = null;
    element.querySelector<HTMLButtonElement>('header button')!.click();
    await renderChanges(fixture);
    expect(element.textContent).toContain('Incidencias por estado');
    expect(element.textContent).not.toContain('Tiempos medios');
  });
});
