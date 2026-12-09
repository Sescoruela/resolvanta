import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, OnChanges, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Attachment, AttachmentList, Comment, HistoryItem, Incident, IncidentApi, Status } from './incident-api';
import { activeStatuses, failureMessage, failureStatus, statusLabels } from './incident-labels';
import { IncidentSession } from './incident-session';

const eventLabels: Record<string, string> = {
  Created: 'Incidencia abierta',
  AssignmentChanged: 'Asignación actualizada',
  DescriptionChanged: 'Descripción actualizada',
  ClassificationChanged: 'Prioridad actualizada',
  StateChanged: 'Estado actualizado',
  CommentAdded: 'Comentario publicado',
  CommentEdited: 'Comentario editado',
  AttachmentAdded: 'Archivo adjuntado',
  AttachmentWithdrawn: 'Adjunto retirado',
  RelationAdded: 'Relación añadida',
  CategoryChanged: 'Categoría actualizada',
};

@Component({
  selector: 'app-incident-conversation',
  imports: [DatePipe, DecimalPipe, FormsModule, NgTemplateOutlet],
  templateUrl: './incident-conversation.html',
  styleUrls: ['./incident-ui.css', './incident-conversation.css'],
})
export class IncidentConversation implements OnChanges {
  readonly ticket = input.required<Incident>();
  readonly changed = output<void>();
  protected readonly session = inject(IncidentSession);
  protected readonly tab = signal<'comments' | 'history'>('comments');
  protected readonly notes = signal<Comment[]>([]);
  protected readonly events = signal<HistoryItem[]>([]);
  protected readonly commentNext = signal<number | null>(null);
  protected readonly historyNext = signal<number | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly conflict = signal(false);
  protected readonly editable = computed(() => {
    const status = this.ticket().status;
    return activeStatuses.includes(status) || status === 'Resolved';
  });
  protected body = '';
  protected internal = false;
  protected editing: Comment | null = null;
  protected draft = '';

  protected readonly attachments = signal<AttachmentList | null>(null);
  protected readonly attachmentBusy = signal(false);
  protected readonly attachmentLoading = signal(false);
  protected readonly attachmentError = signal('');
  protected withdrawal: Attachment | null = null;
  protected withdrawalReason = '';
  private attachmentRequest = 0;

  private generation = 0;
  private activeTicket = '';
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  ngOnChanges() {
    void this.loadAttachments();
    const id = this.ticket().id;
    if (this.activeTicket !== id) {
      this.activeTicket = id;
      this.attachments.set(null);
      this.attachmentError.set('');
      this.withdrawal = null;
      this.notes.set([]);
      this.events.set([]);
      this.body = '';
      this.editing = null;
      this.draft = '';
      this.internal = false;
      this.tab.set('comments');
    }
    void this.reload();
  }

  protected select(tab: 'comments' | 'history') {
    if (this.tab() === tab) return;
    this.tab.set(tab);
    void this.reload();
  }

  protected reload() {
    return this.fetch(this.tab(), 0, true);
  }

  protected attachmentsFor(commentId: string | null) {
    return this.attachments()?.items.filter((item) => item.commentId === commentId) ?? [];
  }

  protected attachmentUrl(attachment: Attachment) {
    return this.api.attachmentUrl(this.ticket().id, attachment.id);
  }

  protected beginWithdrawal(attachment: Attachment) {
    this.withdrawal = attachment;
    this.withdrawalReason = '';
  }

  protected uploadAttachment(event: Event, commentId: string | null) {
    const control = event.target as HTMLInputElement;
    const file = control.files?.[0];
    control.value = '';
    if (!file) return;
    if (file.size > (this.attachments()?.maxBytes ?? 0)) {
      this.attachmentError.set('El archivo supera el tamaño permitido.');
      return;
    }
    void this.saveAttachment(() => this.api.uploadAttachment(this.ticket().id, file, commentId));
  }

  protected withdrawAttachment() {
    const attachment = this.withdrawal;
    if (!attachment || !this.withdrawalReason.trim()) return;
    void this.saveAttachment(() =>
      this.api.withdrawAttachment(this.ticket().id, attachment.id, this.withdrawalReason.trim()));
  }

  protected async loadAttachments() {
    const id = this.ticket().id;
    const request = ++this.attachmentRequest;
    this.attachmentLoading.set(true);
    try {
      const result = await this.api.attachments(id);
      if (request === this.attachmentRequest) this.attachments.set(result);
    } catch (error) {
      if (request !== this.attachmentRequest) return;
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.attachmentError.set('No se pudieron cargar los adjuntos.');
    } finally {
      if (request === this.attachmentRequest) this.attachmentLoading.set(false);
    }
  }

  private async saveAttachment(write: () => Promise<unknown>) {
    if (this.attachmentBusy()) return;
    const id = this.ticket().id;
    this.attachmentError.set('');
    this.attachmentBusy.set(true);
    try {
      await write();
      if (id !== this.ticket().id) return;
      this.withdrawal = null;
      this.changed.emit();
    } catch (error) {
      if (id !== this.ticket().id) return;
      const status = failureStatus(error);
      if (status === 401) {
        await this.router.navigateByUrl('/acceder');
      } else if (status === 413) {
        this.attachmentError.set('El archivo supera el tamaño permitido.');
      } else if (status === 415) {
        this.attachmentError.set('Selecciona un PDF, PNG o JPEG válido.');
      } else if (status === 409) {
        this.attachmentError.set('La incidencia ha cambiado o ha alcanzado el límite de adjuntos.');
        this.changed.emit();
      } else if (status === 503 && this.withdrawal) {
        this.attachmentError.set('La descarga está bloqueada. Reintenta la retirada para completar el borrado.');
        this.changed.emit();
      } else {
        this.attachmentError.set(failureMessage(error, 'No se pudo guardar el cambio en los adjuntos.'));
      }
    } finally {
      this.attachmentBusy.set(false);
    }
  }

  protected loadMore() {
    const tab = this.tab();
    const offset = tab === 'comments' ? this.commentNext() : this.historyNext();
    if (offset !== null) return this.fetch(tab, offset, false);
    return Promise.resolve();
  }

  protected addComment() {
    return this.save(() => this.api.comment(this.ticket().id, this.body.trim(), this.internal),
      () => { this.body = ''; this.internal = false; });
  }

  protected beginEdit(comment: Comment) {
    this.editing = comment;
    this.draft = comment.body;
  }

  protected saveEdit() {
    const comment = this.editing;
    if (!comment) return Promise.resolve();
    return this.save(() => this.api.editComment(this.ticket().id, comment.id, this.draft.trim(), comment.version),
      () => { this.editing = null; });
  }

  protected async refreshConflict() {
    const comment = this.editing;
    try {
      if (comment) this.editing = await this.api.getComment(this.ticket().id, comment.id);
      this.changed.emit();
    } catch (error) {
      await this.showError(error, 'No se pudo actualizar el comentario. Conservamos lo que escribiste.');
    }
  }

  protected label(event: HistoryItem): string {
    if (!event.isPublic && event.kind === 'CommentAdded') return 'Nota interna añadida';
    if (!event.isPublic && event.kind === 'CommentEdited') return 'Nota interna editada';
    return eventLabels[event.kind] ?? 'Incidencia actualizada';
  }

  protected state(value: unknown): string {
    return typeof value === 'string' && Object.hasOwn(statusLabels, value) ? statusLabels[value as Status] : '';
  }

  protected text(value: unknown): string {
    return typeof value === 'string' ? value : '';
  }

  private async fetch(tab: 'comments' | 'history', offset: number, reset: boolean) {
    const generation = ++this.generation;
    this.loading.set(true);
    this.error.set('');
    this.conflict.set(false);
    try {
      if (tab === 'comments') {
        const page = await this.api.comments(this.ticket().id, offset);
        if (generation !== this.generation) return;
        this.notes.update((items) => reset ? page.items : [...items, ...page.items]);
        this.commentNext.set(page.nextOffset);
        if (reset && this.editing) {
          this.editing = page.items.find((comment) => comment.id === this.editing?.id) ?? this.editing;
        }
      } else {
        const page = await this.api.history(this.ticket().id, offset);
        if (generation !== this.generation) return;
        this.events.update((items) => reset ? page.items : [...items, ...page.items]);
        this.historyNext.set(page.nextOffset);
      }
    } catch (error) {
      if (generation === this.generation) await this.showError(error, 'No se pudo cargar esta vista.');
    } finally {
      if (generation === this.generation) this.loading.set(false);
    }
  }

  private async save(write: () => Promise<Comment>, after: () => void) {
    if (this.saving()) return;

    this.saving.set(true);
    this.error.set('');
    this.conflict.set(false);
    try {
      await write();
      after();
      this.changed.emit();
    } catch (error) {
      await this.showError(error, 'No se pudo guardar el comentario. Conservamos lo que escribiste.');
    } finally {
      this.saving.set(false);
    }
  }

  private async showError(error: unknown, fallback: string) {
    if (failureStatus(error) === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.conflict.set(failureStatus(error) === 409);
    this.error.set(failureMessage(error, fallback));
  }
}
