import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { failureStatus } from '../incidents/incident-labels';
import { KnowledgeApi, PublishedArticle } from './knowledge-api';

@Component({
  imports: [DatePipe, RouterLink],
  styleUrls: ['../incidents/incident-ui.css', './knowledge.css'],
  template: `
    <a class="back" routerLink="/incidencias/conocimiento">Volver a la biblioteca</a>
    @if (error()) { <p class="notice notice-error" role="alert">{{ error() }}</p> }
    @if (loading()) { <p class="loading" role="status">Cargando artículo…</p> }
    @if (article(); as item) {
      <header class="page-head">
        <div>
          <h1>{{ item.title }}</h1>
          <p class="muted">Versión {{ item.number }} · {{ item.publishedAt | date: 'dd/MM/yyyy' }}</p>
        </div>
      </header>
      <article class="panel content-text">{{ item.body }}</article>
    }
  `,
})
export class ArticleReader implements OnInit {
  protected readonly article = signal<PublishedArticle | null>(null);
  protected readonly error = signal('');
  protected readonly loading = signal(false);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(KnowledgeApi);
  private readonly destroy = inject(DestroyRef);
  private request = 0;

  ngOnInit() {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroy)).subscribe((params) =>
      void this.load(params.get('articleId')!));
  }

  private async load(id: string) {
    const request = ++this.request;
    this.article.set(null);
    this.error.set('');
    this.loading.set(true);
    try {
      const article = await this.api.published(id);
      if (request === this.request) this.article.set(article);
    } catch (error) {
      if (request !== this.request) return;
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.error.set(failureStatus(error) === 404 ? 'El artículo no está disponible.' : 'No se pudo cargar el artículo.');
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
}
