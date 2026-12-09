import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { IncidentAi } from './incident-ai';
import { AiProposal, Incident, IncidentApi } from './incident-api';

async function renderChanges(fixture: ComponentFixture<IncidentAi>) {
  await new Promise<void>((resolve) => setTimeout(resolve, 0));
  fixture.detectChanges();
}

describe('Incident AI proposal', () => {
  const ticket: Incident = {
    id: 'ai-test', code: 'SUP-42', status: 'New', title: 'Incidencia', clientCompanyId: 'company-test',
    assigneeId: null, version: 3,
  };

  async function render(initial: AiProposal, final: AiProposal) {
    let current = initial;
    const proposalAction = vi.fn(async () => { current = final; });
    await TestBed.configureTestingModule({
      imports: [IncidentAi],
      providers: [
        provideRouter([]), { provide: IncidentApi, useValue: { proposal: async () => current, proposalAction } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(IncidentAi);
    fixture.componentRef.setInput('ticket', ticket);
    fixture.detectChanges();
    await renderChanges(fixture);
    return { fixture, element: fixture.nativeElement as HTMLElement, proposalAction };
  }

  it('sends the edited proposal only when support submits it', async () => {
    const { fixture, element, proposalAction } = await render({
      status: 'Ready', version: 7, draft: 'Borrador original', summary: 'Resumen', impact: 'Low', urgency: 'Medium',
      sources: [{ id: 'guide', title: 'Manual de prueba', number: 2 }],
    }, { status: 'Sent', version: 8, replyCommentId: 'comment' });
    expect(element.textContent).toContain('Manual de prueba · versión 2');
    expect(proposalAction).not.toHaveBeenCalled();
    const draft = element.querySelector<HTMLTextAreaElement>('textarea')!;
    draft.value = 'Texto revisado';
    draft.dispatchEvent(new Event('input'));
    await renderChanges(fixture);
    element.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    await renderChanges(fixture);
    expect(proposalAction).toHaveBeenCalledWith(ticket.id, 'enviar', { version: 7, body: 'Texto revisado' });
    expect(element.textContent).toContain('Respuesta revisada y publicada.');
  });

  it('marks an automatic reply as reviewed without offering another send', async () => {
    const { fixture, element, proposalAction } = await render({
      status: 'AutoSent', version: 12, replyCommentId: 'comment',
    }, { status: 'Reviewed', version: 13, replyCommentId: 'comment', reviewedAt: '2026-01-02T10:00:00Z' });
    expect(element.querySelector('button[type="submit"]')).toBeNull();
    [...element.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === 'Conforme')!.click();
    await renderChanges(fixture);
    expect(proposalAction).toHaveBeenCalledWith(ticket.id, 'revisar', { version: 12, needsCorrection: false });
    expect(element.textContent).toContain('Respuesta automática revisada');
  });

  it('records when a sent reply requires correction', async () => {
    const { fixture, element, proposalAction } = await render({
      status: 'AutoSent', version: 12, replyCommentId: 'comment',
    }, { status: 'Reviewed', version: 13, replyCommentId: 'comment', reviewNeedsCorrection: true });
    [...element.querySelectorAll<HTMLButtonElement>('button')]
      .find((button) => button.textContent?.trim() === 'Requiere corrección')!.click();
    await renderChanges(fixture);
    expect(proposalAction).toHaveBeenCalledWith(ticket.id, 'revisar', { version: 12, needsCorrection: true });
    expect(element.textContent).toContain('requiere corrección');
  });
});
