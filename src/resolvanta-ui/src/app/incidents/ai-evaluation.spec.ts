import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { AiEvaluation } from './ai-evaluation';
import { AiEvaluationReport, AiPeriod, IncidentApi } from './incident-api';
import { IncidentSession } from './incident-session';

async function renderChanges(fixture: ComponentFixture<AiEvaluation>) {
  await new Promise<void>((resolve) => setTimeout(resolve, 0));
  fixture.detectChanges();
  await fixture.whenStable();
}

describe('AI evaluation', () => {
  const sample: AiEvaluationReport = {
    since: '2026-01-02T10:00:00Z', until: '2026-01-09T10:00:00Z',
    models: [{
      model: 'modelo-prueba', provider: 'OpenAI', attempts: 4,
      outcomes: { ready: 3, noSources: 1, failed: 0, interrupted: 0, running: 0 },
      reviews: {
        manualAccepted: 1, manualCorrected: 1, discarded: 0, superseded: 0,
        autoPending: 0, autoAccepted: 0, autoNeedsCorrection: 1,
      },
      latency: { samples: 3, averageMs: 120 },
      input: { samples: 2, tokens: 80 }, output: { samples: 0, tokens: null },
    }],
  };

  async function render(technician: boolean) {
    const aiEvaluation = vi.fn(async (days: AiPeriod) => days === 7 ? sample : { ...sample, models: [] });
    await TestBed.configureTestingModule({
      imports: [AiEvaluation],
      providers: [
        provideRouter([]), { provide: IncidentApi, useValue: { aiEvaluation } },
        { provide: IncidentSession, useValue: { technician: () => technician } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(AiEvaluation);
    fixture.detectChanges();
    await renderChanges(fixture);
    return { fixture, element: fixture.nativeElement as HTMLElement, aiEvaluation };
  }

  it('shows review and usage counts and reloads the chosen period', async () => {
    const { fixture, element, aiEvaluation } = await render(true);
    expect(element.textContent).toContain('modelo-prueba');
    expect(element.textContent).toContain('120 ms');
    const usage = [...element.querySelectorAll('dt')].find((term) => term.textContent === 'Tokens de salida')!;
    expect(usage.nextElementSibling?.textContent).toBe('Sin datos');
    const correction = [...element.querySelectorAll('dt')]
      .find((term) => term.textContent === 'Automáticos marcados para corrección')!;
    expect(correction.nextElementSibling?.textContent).toBe('1');
    expect(aiEvaluation).toHaveBeenCalledWith(7);

    [...element.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === '30 días')!.click();
    await renderChanges(fixture);
    expect(aiEvaluation).toHaveBeenCalledWith(30);
    expect(element.textContent).toContain('Todavía no hay intentos registrados en este periodo.');
  });

  it('does not request the report for a non-technical session', async () => {
    const { element, aiEvaluation } = await render(false);
    expect(aiEvaluation).not.toHaveBeenCalled();
    expect(element.textContent).toContain('Solo soporte puede consultar la evaluación.');
    expect(element.querySelector('button')).toBeNull();
  });
});
