import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, switchMap } from 'rxjs';
import { OffsetPage } from '../incidents/incident-api';

export type ArticleAudience = 'Internal' | 'Shared' | 'Client';

export const audienceLabels: Record<ArticleAudience, string> = {
  Internal: 'Interno', Shared: 'Compartido', Client: 'Exclusivo de un cliente',
};

export interface ArticleSummary {
  id: string;
  title: string;
  number: number;
  publishedAt: string;
}

export interface PublishedArticle extends ArticleSummary {
  body: string;
  authorName?: string;
  autoReply?: string | null;
}

export interface ManagedArticleSummary {
  id: string;
  draftTitle: string;
  audience: ArticleAudience;
  archivedAt: string | null;
  publishedNumber: number | null;
}

export interface ManagedArticle extends ManagedArticleSummary {
  draftBody: string;
  draftAutoReply?: string | null;
  draftPending: boolean;
  version: number;
  companyName: string | null;
}

@Injectable({ providedIn: 'root' })
export class KnowledgeApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/conocimiento';

  library(q: string, offset: number) {
    return this.page<ArticleSummary>(this.root, offset, q);
  }

  suggest(draft: { title: string; description: string }) {
    return this.post<ArticleSummary[]>(this.root + '/sugerencias', draft);
  }

  published(id: string) {
    return firstValueFrom(this.http.get<PublishedArticle>(this.root + '/' + id));
  }

  managed(q: string, offset: number) {
    return this.page<ManagedArticleSummary>(this.root + '/gestion', offset, q);
  }

  draft(id: string) {
    return firstValueFrom(this.http.get<ManagedArticle>(this.root + '/gestion/' + id));
  }

  revision(id: string, number: number) {
    return firstValueFrom(this.http.get<PublishedArticle>(this.root + '/gestion/' + id + '/versiones/' + number));
  }

  companies(q: string) {
    return firstValueFrom(this.http.get<{ id: string; name: string }[]>(this.root + '/gestion/empresas', { params: { q } }));
  }

  create(body: { title: string; body: string; audience: ArticleAudience; clientCompanyId: string | null; autoReply: string }) {
    return this.write<{ id: string }>(this.root + '/gestion', body);
  }

  update(id: string, operation: 'borrador' | 'publicar' | 'archivar', body: object) {
    return this.write<void>(this.root + '/gestion/' + id + '/' + operation, body);
  }

  linked(incidentId: string, offset: number) {
    return this.page<ArticleSummary>('/api/incidencias/' + incidentId + '/articulos', offset);
  }

  candidates(incidentId: string, q: string, offset: number) {
    return this.page<ArticleSummary>('/api/incidencias/' + incidentId + '/articulos/disponibles', offset, q);
  }

  link(incidentId: string, articleId: string) {
    return this.write<void>('/api/incidencias/' + incidentId + '/articulos', { articleId });
  }

  private page<T>(path: string, offset: number, q = '') {
    return firstValueFrom(this.http.get<OffsetPage<T>>(path, { params: { offset, q } }));
  }

  private write<T>(path: string, body: object) {
    return firstValueFrom(this.post<T>(path, body));
  }

  private post<T>(path: string, body: object) {
    return this.http.get('/api/auth/csrf', { responseType: 'text' }).pipe(
      switchMap(() => this.http.post<T>(path, body)),
    );
  }
}
