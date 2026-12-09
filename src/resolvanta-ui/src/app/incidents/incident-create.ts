import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { catchError, distinctUntilChanged, EMPTY, Subject, switchMap, timer } from 'rxjs';
import { ArticleSummary, KnowledgeApi } from '../knowledge/knowledge-api';
import { IncidentApi } from './incident-api';
import { failureMessage, failureStatus } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './incident-create.html',
  styleUrls: ['./incident-ui.css', './incident-create.css'],
})
export class IncidentCreate implements OnInit {
  protected readonly session = inject(IncidentSession);
  protected readonly saving = signal(false);
  protected readonly categories = signal<{ id: string; name: string }[]>([]);
  protected categoryId = '';
  protected readonly error = signal('');
  protected readonly suggestions = signal<ArticleSummary[]>([]);
  protected readonly suggestionError = signal(false);
  protected title = '';
  protected description = '';
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  private readonly knowledge = inject(KnowledgeApi);
  private readonly draftChanges = new Subject<{ title: string; description: string }>();

  constructor() {
    this.draftChanges.pipe(
      distinctUntilChanged((previous, current) =>
        previous.title === current.title && previous.description === current.description),
      switchMap((draft) => {
        this.suggestions.set([]);
        this.suggestionError.set(false);
        if (!/[\p{L}\p{N}]{3}/u.test(draft.title + ' ' + draft.description)) return EMPTY;

        return timer(350).pipe(
          switchMap(() => this.knowledge.suggest(draft)),
          catchError(() => {
            this.suggestionError.set(true);
            return EMPTY;
          }),
        );
      }),
      takeUntilDestroyed(),
    ).subscribe((articles) => this.suggestions.set(articles));
  }

  async ngOnInit() {
    if (!this.session.canOpen()) return;
    try {
      this.categories.set(await this.api.categories());
    } catch {
      this.categories.set([]);
    }
  }

  protected updateSuggestions() {
    this.draftChanges.next({ title: this.title.trim(), description: this.description.trim() });
  }

  protected async submit() {
    if (this.saving()) return;

    this.saving.set(true);
    this.error.set('');
    try {
      const result = await this.api.create({
        title: this.title.trim(), description: this.description.trim(),
        ...(this.categoryId ? { categoryId: this.categoryId } : {}),
      });
      await this.router.navigate(['/incidencias', result.id]);
    } catch (error) {
      if (failureStatus(error) === 401) await this.router.navigateByUrl('/acceder');
      else this.error.set(failureMessage(error, 'No se pudo abrir la incidencia. Conservamos lo que escribiste.'));
    } finally {
      this.saving.set(false);
    }
  }
}
