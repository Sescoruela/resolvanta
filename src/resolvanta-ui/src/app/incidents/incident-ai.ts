import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, input, OnChanges, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { timer } from 'rxjs';
import { AiProposal, Incident, IncidentApi } from './incident-api';
import { failureStatus, levelLabels } from './incident-labels';

@Component({
  selector: 'app-incident-ai',
  imports: [DatePipe, FormsModule],
  templateUrl: './incident-ai.html',
  styleUrls: ['./incident-ui.css', './incident-ai.css'],
})
export class IncidentAi implements OnChanges {
  readonly ticket = input.required<Incident>();
  readonly changed = output<void>();
  protected readonly proposal = signal<AiProposal | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly levelLabels = levelLabels;
  protected draft = '';

  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);
  private readonly destroy = inject(DestroyRef);
  private active = '';
  private request = 0;

  constructor() {
    timer(2000, 2000).pipe(takeUntilDestroyed(this.destroy)).subscribe(() => {
      const current = this.proposal();
      if (!this.busy() && (current?.status === 'Queued' || current?.status === 'Running')) void this.load();
    });
  }

  ngOnChanges() {
    if (this.active === this.ticket().id) return;
    this.active = this.ticket().id;
    this.proposal.set(null);
    this.draft = '';
    this.error.set('');
    void this.load();
  }

  protected async load() {
    const id = this.active;
    const request = ++this.request;
    try {
      const current = await this.api.proposal(id);
      if (request !== this.request) return;
      const previous = this.proposal();
      this.error.set('');
      this.proposal.set(current);
      if (current.status === 'Ready' && current.version !== previous?.version) this.draft = current.draft ?? '';
      if (previous && current.replyCommentId && current.replyCommentId !== previous.replyCommentId) this.changed.emit();
    } catch (error) {
      if (request === this.request) await this.showError(error, 'No se pudo consultar la propuesta.');
    }
  }

  protected canGenerate() {
    const status = this.ticket().status;
    const proposal = this.proposal()?.status;
    return status !== 'Closed' && status !== 'Cancelled' && proposal !== undefined &&
      !['Queued', 'Running', 'Sent', 'AutoSent', 'Reviewed'].includes(proposal);
  }

  protected async act(operation: 'generar' | 'enviar' | 'descartar' | 'revisar', needsCorrection = false) {
    if (this.busy()) return;
    const id = this.active;
    const version = this.proposal()?.version ?? null;
    this.error.set('');
    this.busy.set(true);
    try {
      const payload = operation === 'enviar' ? { version, body: this.draft.trim() }
        : operation === 'revisar' ? { version, needsCorrection } : { version };
      await this.api.proposalAction(id, operation, payload);
      if (id === this.active) await this.load();
    } catch (error) {
      if (id === this.active) await this.showError(error, 'No se pudo guardar la acción.');
    } finally {
      this.busy.set(false);
    }
  }

  private async showError(error: unknown, fallback: string) {
    const status = failureStatus(error);
    if (status === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(status === 503 ? 'El proveedor de IA no está disponible. Puedes atender la incidencia desde la conversación.'
      : status === 409 ? 'La incidencia, las fuentes o la propuesta han cambiado. Actualiza la propuesta antes de enviar.'
        : fallback);
  }
}
