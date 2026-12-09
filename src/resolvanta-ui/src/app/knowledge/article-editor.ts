import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { failureStatus } from '../incidents/incident-labels';
import { IncidentSession } from '../incidents/incident-session';
import { ArticleAudience, audienceLabels, KnowledgeApi, ManagedArticle, PublishedArticle } from './knowledge-api';

@Component({
  imports: [DatePipe, FormsModule, RouterLink],
  templateUrl: './article-editor.html',
  styleUrls: ['../incidents/incident-ui.css', './knowledge.css'],
})
export class ArticleEditor implements OnInit {
  protected readonly draft = signal<ManagedArticle | null>(null);
  protected readonly revision = signal<PublishedArticle | null>(null);
  protected readonly companies = signal<{ id: string; name: string }[]>([]);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly searchingCompanies = signal(false);
  protected readonly error = signal('');
  protected readonly saved = signal('');
  protected readonly access = inject(IncidentSession);
  protected readonly audienceLabels = audienceLabels;
  protected id: string | null = null;
  protected title = '';
  protected body = '';
  protected autoReply = '';
  protected audience: ArticleAudience = 'Internal';
  protected companyId = '';
  protected companyQuery = '';
  protected revisionNumber: number | null = null;
  protected confirmingArchive = false;

  private readonly api = inject(KnowledgeApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroy = inject(DestroyRef);

  ngOnInit() {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroy)).subscribe((params) => {
      this.id = params.get('articleId');
      this.draft.set(null);
      this.revision.set(null);
      this.confirmingArchive = false;
      if (this.id) void this.load();
    });
  }

  protected async load() {
    const id = this.id;
    if (!id) return;
    this.error.set('');
    this.loading.set(true);
    try {
      const current = await this.api.draft(id);
      if (id !== this.id) return;
      this.draft.set(current);
      this.title = current.draftTitle;
      this.body = current.draftBody;
      this.autoReply = current.draftAutoReply ?? '';
    } catch (error) {
      if (id === this.id) await this.showError(error, 'No se pudo cargar el borrador.');
    } finally {
      if (id === this.id) this.loading.set(false);
    }
  }

  protected selectAudience(audience: ArticleAudience) {
    this.audience = audience;
    this.companyId = '';
    if (audience === 'Client') void this.findCompanies();
  }

  protected async findCompanies() {
    if (this.searchingCompanies()) return;
    this.error.set('');
    this.searchingCompanies.set(true);
    try {
      const companies = await this.api.companies(this.companyQuery.trim());
      this.companies.set(companies);
      if (!companies.some((company) => company.id === this.companyId)) this.companyId = '';
    } catch (error) {
      await this.showError(error, 'No se pudieron cargar las empresas.');
    } finally {
      this.searchingCompanies.set(false);
    }
  }

  protected changed(current: ManagedArticle) {
    return this.title.trim() !== current.draftTitle || this.body.trim() !== current.draftBody
      || this.autoReply.trim() !== (current.draftAutoReply ?? '');
  }

  protected saveDraft() {
    if (!this.title.trim() || !this.body.trim()) return Promise.resolve();
    const draft = this.draft();
    if (draft) return this.update('borrador', {
      title: this.title.trim(), body: this.body.trim(), autoReply: this.autoReply.trim(),
    });
    return this.create();
  }

  private async create() {
    if (this.id || this.saving() || (this.audience === 'Client' && !this.companyId)) return;
    this.saving.set(true);
    this.error.set('');
    try {
      const created = await this.api.create({
        title: this.title.trim(), body: this.body.trim(), audience: this.audience,
        clientCompanyId: this.audience === 'Client' ? this.companyId : null,
        autoReply: this.autoReply.trim(),
      });
      await this.router.navigate(['/incidencias/conocimiento/gestion', created.id]);
    } catch (error) {
      await this.showError(error, 'No se pudo crear el artículo.');
    } finally {
      this.saving.set(false);
    }
  }

  protected async update(operation: 'borrador' | 'publicar' | 'archivar', values: object = {}) {
    const draft = this.draft();
    if (!draft || this.saving() || this.loading()) return;
    const id = draft.id;
    this.error.set('');
    this.saved.set('');
    this.saving.set(true);
    try {
      await this.api.update(id, operation, { ...values, version: draft.version });
      if (id !== this.id) return;
      this.confirmingArchive = false;
      this.saved.set({ borrador: 'Borrador guardado.', publicar: 'Versión publicada.', archivar: 'Artículo archivado.' }[operation]);
      await this.load();
    } catch (error) {
      if (id === this.id) await this.showError(error, 'No se pudo guardar el cambio.');
    } finally {
      this.saving.set(false);
    }
  }

  protected async loadRevision() {
    if (!this.id || !this.revisionNumber) return;
    const id = this.id;
    this.error.set('');
    try {
      const revision = await this.api.revision(id, this.revisionNumber);
      if (id === this.id) this.revision.set(revision);
    } catch (error) {
      if (id === this.id) await this.showError(error, 'No se pudo cargar la versión.');
    }
  }

  private async showError(error: unknown, fallback: string) {
    const status = failureStatus(error);
    if (status === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(status === 409 ? 'El artículo cambió en otra sesión. Carga la versión actual antes de seguir.'
      : status === 403 ? 'Tu cuenta no tiene acceso a la gestión de artículos.' : fallback);
  }
}
