import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { failureStatus } from '../incidents/incident-labels';
import { IncidentSession } from '../incidents/incident-session';
import { ArticleSummary, audienceLabels, KnowledgeApi, ManagedArticleSummary } from './knowledge-api';

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './article-library.html',
  styleUrls: ['../incidents/incident-ui.css', './knowledge.css'],
})
export class ArticleLibrary implements OnInit {
  protected readonly management = inject(ActivatedRoute).snapshot.data['management'] === true;
  protected readonly session = inject(IncidentSession);
  protected readonly articles = signal<ArticleSummary[]>([]);
  protected readonly drafts = signal<ManagedArticleSummary[]>([]);
  protected readonly next = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly audienceLabels = audienceLabels;
  protected query = '';

  private term = '';
  private readonly api = inject(KnowledgeApi);
  private readonly router = inject(Router);

  ngOnInit() {
    void this.search();
  }

  protected search() {
    this.term = this.query.trim();
    return this.load();
  }

  protected async load(append = false) {
    if (this.busy()) return;
    this.error.set('');
    this.busy.set(true);
    try {
      const offset = append ? this.next() ?? 0 : 0;
      if (this.management) {
        const page = await this.api.managed(this.term, offset);
        this.drafts.update((items) => append ? [...items, ...page.items] : page.items);
        this.next.set(page.nextOffset);
      } else {
        const page = await this.api.library(this.term, offset);
        this.articles.update((items) => append ? [...items, ...page.items] : page.items);
        this.next.set(page.nextOffset);
      }
    } catch (error) {
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.error.set(failureStatus(error) === 403 ? 'Tu cuenta no tiene acceso a la gestión de artículos.'
        : 'No se pudieron cargar los artículos.');
    } finally {
      this.busy.set(false);
    }
  }
}
