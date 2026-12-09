import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type Status = 'New' | 'InProgress' | 'WaitingForRequester' | 'Resolved' | 'Closed' | 'Cancelled';
export type Level = 'Low' | 'Medium' | 'High';
export type Priority = Level | 'Critical';
export type Assignment = '' | 'mine' | 'assigned' | 'unassigned';

export interface Incident {
  id: string;
  code: string;
  status: Status;
  clientCompanyId: string | null;
  clientCompanyName?: string;
  assigneeId: string | null;
  assigneeName?: string;
  version: number;
  title?: string;
  categoryId?: string;
  categoryName?: string;
  description?: string;
  createdById?: string;
  requesterId?: string;
  createdAt?: string;
  impact?: Level;
  urgency?: Level;
  calculatedPriority?: Priority;
  priority?: Priority;
  solution?: string;
  pendingInformation?: string;
}

export interface AiSourceReference {
  id: string;
  number: number;
  title: string;
}

export type AiPeriod = 7 | 30;

interface AiEvaluationModel {
  provider: string;
  model: string;
  attempts: number;
  outcomes: { ready: number; noSources: number; failed: number; interrupted: number; running: number };
  reviews: {
    manualAccepted: number; manualCorrected: number; discarded: number; superseded: number;
    autoPending: number; autoAccepted: number; autoNeedsCorrection: number;
  };
  latency: { samples: number; averageMs: number | null };
  input: { samples: number; tokens: number | null };
  output: { samples: number; tokens: number | null };
}

export interface AiEvaluationReport {
  since: string;
  until: string;
  models: AiEvaluationModel[];
}

export interface AiProposal {
  status: 'Idle' | 'Queued' | 'Running' | 'Ready' | 'NoSources' | 'Failed' | 'Discarded' | 'Sent' | 'AutoSent' | 'Reviewed';
  version?: number;
  impact?: Level | null;
  urgency?: Level | null;
  summary?: string | null;
  draft?: string | null;
  sources?: AiSourceReference[];
  replyCommentId?: string | null;
  reviewedAt?: string | null;
  reviewNeedsCorrection?: boolean | null;
}

export interface Comment {
  id: string;
  authorId: string;
  authorName: string;
  body: string;
  isInternal: boolean;
  createdAt: string;
  editedAt: string | null;
  isAutomated?: boolean;
  sources?: AiSourceReference[];
  version: number;
}


export interface Attachment {
  id: string;
  commentId: string | null;
  name: string;
  size: number;
}

export interface AttachmentList {
  items: Attachment[];
  maxBytes: number;
  maxFiles: number;
}

export interface HistoryItem {
  id: string;
  kind: string;
  actorName: string;
  createdAt: string;
  isPublic: boolean;
  publicNote?: string | null;
  internalNote?: string;
  previousValues?: Record<string, unknown>;
  newValues?: Record<string, unknown>;
}

export type RelationKind = 'Duplicate' | 'Related';

export interface IncidentRelation {
  id: string;
  code: string;
  title: string;
  status: Status;
  kind: RelationKind;
}

export interface IncidentNotification {
  id: string;
  incidentId: string;
  code: string;
  kind: 'Assigned' | 'Reply' | 'StatusChanged';
  status: Status | null;
  createdAt: string;
  readAt: string | null;
}

interface AverageDuration {
  sample: number;
  averageSeconds: number | null;
}

export interface IncidentSummary {
  states: { status: Status; count: number }[];
  times: { resolution: AverageDuration; closure: AverageDuration } | null;
}

export interface IncidentFilters {
  q: string;
  status: Status | '';
  priority: Priority | '';
  assignment: Assignment;
}

export interface OffsetPage<T> {
  items: T[];
  nextOffset: number | null;
}

@Injectable({ providedIn: 'root' })
export class IncidentApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/incidencias';

  list(filters: IncidentFilters, before: number | null = null, limit?: number) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(filters)) {
      if (value) params = params.set(key, value);
    }
    if (before !== null) params = params.set('before', before);
    if (limit !== undefined) params = params.set('limit', limit);
    return firstValueFrom(
      this.http.get<{ items: Incident[]; nextBefore: number | null }>(this.root, { params }),
    );
  }

  get(id: string) {
    return firstValueFrom(this.http.get<Incident>(`${this.root}/${id}`));
  }

  technicians() {
    return firstValueFrom(this.http.get<{ id: string; name: string }[]>(`${this.root}/tecnicos`));
  }

  categories() {
    return firstValueFrom(this.http.get<{ id: string; name: string }[]>(this.root + '/categorias'));
  }

  create(body: { title: string; description: string; categoryId?: string }) {
    return this.write<Incident>(this.root, body);
  }

  change(id: string, operation: 'asignar' | 'editar' | 'prioridad' | 'estado' | 'categoria', body: object) {
    return this.write<{ version: number }>(`${this.root}/${id}/${operation}`, body);
  }

  comments(id: string, offset = 0) {
    return this.page<Comment>(id, 'comentarios', offset);
  }

  getComment(id: string, commentId: string) {
    return firstValueFrom(this.http.get<Comment>(`${this.root}/${id}/comentarios/${commentId}`));
  }

  history(id: string, offset = 0) {
    return this.page<HistoryItem>(id, 'historial', offset);
  }

  comment(id: string, body: string, isInternal: boolean) {
    return this.write<Comment>(`${this.root}/${id}/comentarios`, { body, isInternal });
  }

  editComment(id: string, commentId: string, body: string, version: number) {
    return this.write<Comment>(`${this.root}/${id}/comentarios/${commentId}/editar`, { body, version });
  }



  aiEvaluation(days: AiPeriod) {
    return firstValueFrom(this.http.get<AiEvaluationReport>(this.root + '/ia/evaluacion', { params: { days } }));
  }

  proposal(id: string) {
    return firstValueFrom(this.http.get<AiProposal>(`${this.root}/${id}/ia/propuesta`));
  }

  proposalAction(id: string, operation: 'generar' | 'enviar' | 'descartar' | 'revisar', body: object) {
    return this.write<void>(`${this.root}/${id}/ia/propuesta/${operation}`, body);
  }

  attachments(id: string) {
    return firstValueFrom(this.http.get<AttachmentList>(this.attachmentUrl(id)));
  }

  attachmentUrl(id: string, attachmentId?: string) {
    const path = `${this.root}/${id}/adjuntos`;
    return attachmentId ? `${path}/${attachmentId}` : path;
  }

  async uploadAttachment(id: string, file: File, commentId: string | null) {
    await this.csrf();
    return firstValueFrom(this.http.post<Attachment>(this.attachmentUrl(id), file, {
      params: commentId ? { commentId } : {},
      headers: { 'X-Attachment-Name': encodeURIComponent(file.name) },
    }));
  }

  withdrawAttachment(id: string, attachmentId: string, reason: string) {
    return this.write<void>(`${this.attachmentUrl(id, attachmentId)}/retirar`, { reason });
  }

  relations(id: string, before: number | null = null) {
    const params = before === null ? undefined : { before };
    return firstValueFrom(this.http.get<{ items: IncidentRelation[]; nextBefore: number | null }>(
      `${this.root}/${id}/relaciones`, { params },
    ));
  }

  link(id: string, code: string, kind: RelationKind) {
    return this.write<IncidentRelation>(`${this.root}/${id}/relaciones`, { code, kind });
  }


  notifications(before: string | null = null) {
    return firstValueFrom(this.http.get<{ items: IncidentNotification[]; nextBefore: string | null }>(
      `${this.root}/notificaciones`, { params: before === null ? undefined : { before } },
    ));
  }

  unreadNotifications() {
    return firstValueFrom(this.http.get<{ unread: number }>(`${this.root}/notificaciones/no-leidas`));
  }

  markNotificationRead(id: string) {
    return this.write<void>(`${this.root}/notificaciones/${id}/leer`, {});
  }

  summary() {
    return firstValueFrom(this.http.get<IncidentSummary>(`${this.root}/panel`));
  }

  private page<T>(id: string, resource: string, offset: number) {
    return firstValueFrom(this.http.get<OffsetPage<T>>(`${this.root}/${id}/${resource}`, {
      params: { offset },
    }));
  }

  private csrf() {
    return firstValueFrom(this.http.get('/api/auth/csrf', { responseType: 'text' }));
  }

  private async write<T>(path: string, body: object): Promise<T> {
    await this.csrf();
    return firstValueFrom(this.http.post<T>(path, body));
  }
}
