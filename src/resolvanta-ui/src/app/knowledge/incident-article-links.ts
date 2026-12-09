import { Component, inject, input, OnChanges, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { failureStatus } from '../incidents/incident-labels';
import { IncidentSession } from '../incidents/incident-session';
import { ArticleSummary, KnowledgeApi } from './knowledge-api';

@Component({
  selector: 'app-incident-article-links',
  imports: [FormsModule, RouterLink],
  templateUrl: './incident-article-links.html',
  styleUrls: ['../incidents/incident-ui.css', './knowledge.css'],
})
export class IncidentArticleLinks implements OnChanges {
  readonly incidentId = input.required<string>();
  protected readonly session = inject(IncidentSession);
  protected readonly links = signal<ArticleSummary[]>([]);
  protected readonly candidates = signal<ArticleSummary[]>([]);
  protected readonly next = signal<number | null>(null);
  protected readonly nextCandidate = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly linking = signal(false);
  protected readonly error = signal('');
  protected readonly searched = signal(false);
  protected query = '';

  private term = '';
  private readonly api = inject(KnowledgeApi);
  private readonly router = inject(Router);
  private request = 0;

  ngOnChanges() {
    this.links.set([]);
    this.next.set(null);
    this.candidates.set([]);
    this.nextCandidate.set(null);
    this.searched.set(false);
    this.query = '';
    void this.load();
  }

  protected async load(append = false) {
    const id = this.incidentId();
    const request = ++this.request;
    this.error.set('');
    this.busy.set(true);
    try {
      const page = await this.api.linked(id, append ? this.next() ?? 0 : 0);
      if (this.request !== request) return;
      this.links.update((items) => append ? [...items, ...page.items] : page.items);
      this.next.set(page.nextOffset);
    } catch (error) {
      if (this.request === request) await this.showError(error, 'No se pudieron cargar los artículos vinculados.');
    } finally {
      if (this.request === request) this.busy.set(false);
    }
  }

  protected async search(append = false) {
    if (this.linking()) return;
    const id = this.incidentId();
    if (!append) this.term = this.query.trim();
    this.linking.set(true);
    this.error.set('');
    try {
      const page = await this.api.candidates(id, this.term, append ? this.nextCandidate() ?? 0 : 0);
      if (id !== this.incidentId()) return;
      this.candidates.update((rows) => append ? [...rows, ...page.items] : page.items);
      this.nextCandidate.set(page.nextOffset);
      this.searched.set(true);
    } catch (error) {
      if (id === this.incidentId()) await this.showError(error, 'No se pudieron buscar artículos.');
    } finally {
      this.linking.set(false);
    }
  }

  protected async link(article: ArticleSummary) {
    if (this.linking()) return;
    const id = this.incidentId();
    this.linking.set(true);
    this.error.set('');
    try {
      await this.api.link(id, article.id);
      if (id !== this.incidentId()) return;
      this.candidates.set([]);
      this.nextCandidate.set(null);
      this.searched.set(false);
      await this.load();
    } catch (error) {
      if (id === this.incidentId()) {
        await this.showError(error, failureStatus(error) === 409
          ? 'El artículo ya está vinculado.' : 'El artículo ya no está disponible para esta incidencia.');
      }
    } finally {
      this.linking.set(false);
    }
  }

  private async showError(error: unknown, message: string) {
    if (failureStatus(error) === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(message);
  }
}
