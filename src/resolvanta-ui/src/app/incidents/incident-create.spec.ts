import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Observable, Subject } from 'rxjs';
import { vi } from 'vitest';
import { ArticleSummary, KnowledgeApi } from '../knowledge/knowledge-api';
import { IncidentApi } from './incident-api';
import { IncidentCreate } from './incident-create';
import { IncidentSession } from './incident-session';

describe('Incident creation suggestions', () => {
  async function render(suggest: (draft: { title: string; description: string }) => Observable<ArticleSummary[]>) {
    const create = vi.fn(async () => ({ id: 'new-incident' }));
    await TestBed.configureTestingModule({
      imports: [IncidentCreate],
      providers: [
        provideRouter([]), { provide: IncidentSession, useValue: { canOpen: () => true } },
        { provide: IncidentApi, useValue: { create, categories: async () => [] } },
        { provide: KnowledgeApi, useValue: { suggest } },
      ],
    }).compileComponents();

    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(IncidentCreate);
    fixture.detectChanges();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const input = (name: string, value: string) => {
      const field = element.querySelector<HTMLInputElement | HTMLTextAreaElement>('[name="' + name + '"]')!;
      field.value = value;
      field.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    return { fixture, element, input, create, navigate };
  }

  it('ignores a stale result and opens the current suggestion without replacing the draft', async () => {
    const first = new Subject<ArticleSummary[]>();
    const second = new Subject<ArticleSummary[]>();
    const suggest = vi.fn().mockReturnValueOnce(first).mockReturnValueOnce(second);
    const { fixture, element, input } = await render(suggest);

    input('title', 'Acceso bloqueado');
    await vi.waitFor(() => expect(suggest).toHaveBeenCalledTimes(1));
    input('title', 'Impresora desconectada');
    input('description', 'Se desconecta al iniciar.');
    first.next([{ id: 'old', title: 'Acceso anterior', number: 1, publishedAt: '2026-01-02T10:00:00Z' }]);
    fixture.detectChanges();
    expect(element.textContent).not.toContain('Acceso anterior');

    await vi.waitFor(() => expect(suggest).toHaveBeenCalledTimes(2));
    expect(suggest).toHaveBeenLastCalledWith({
      title: 'Impresora desconectada', description: 'Se desconecta al iniciar.',
    });
    second.next([{ id: 'current', title: 'Manual de impresora', number: 2, publishedAt: '2026-01-02T10:00:00Z' }]);
    fixture.detectChanges();
    const link = element.querySelector<HTMLAnchorElement>('.suggestions a')!;
    expect(link.textContent).toBe('Manual de impresora');
    expect(link.getAttribute('href')).toBe('/incidencias/conocimiento/current');
    expect(link.target).toBe('_blank');
    expect(element.querySelector<HTMLTextAreaElement>('textarea')?.value).toBe('Se desconecta al iniciar.');
  });

  it.each(['error', 'sin resultados'] as const)('allows opening the incident when suggestions return %s', async (outcome) => {
    const result = new Subject<ArticleSummary[]>();
    const suggest = vi.fn(() => result);
    const { fixture, element, input, create, navigate } = await render(suggest);
    input('title', 'Incidencia de red');
    input('description', 'La conexión se interrumpe.');
    await vi.waitFor(() => expect(suggest).toHaveBeenCalledTimes(1));
    await fixture.whenStable();

    const submit = element.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(submit.disabled).toBe(false);
    if (outcome === 'error') result.error(new Error('Problema de conexión'));
    else result.next([]);
    fixture.detectChanges();

    expect(element.textContent?.includes('No se pudieron cargar las sugerencias.')).toBe(outcome === 'error');
    expect(submit.disabled).toBe(false);
    submit.click();
    await fixture.whenStable();
    expect(create).toHaveBeenCalledWith({ title: 'Incidencia de red', description: 'La conexión se interrumpe.' });
    expect(navigate).toHaveBeenCalledWith(['/incidencias', 'new-incident']);
  });
});
