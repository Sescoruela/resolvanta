import { Component, inject, input, OnChanges, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { IncidentApi, IncidentRelation, RelationKind } from './incident-api';
import { failureMessage, failureStatus, statusLabels } from './incident-labels';

@Component({
  selector: 'app-incident-relations',
  imports: [FormsModule, RouterLink],
  templateUrl: './incident-relations.html',
  styleUrl: './incident-ui.css',
})
export class IncidentRelations implements OnChanges {
  readonly incidentId = input.required<string>();
  readonly changed = output<void>();
  protected readonly links = signal<IncidentRelation[]>([]);
  protected readonly nextBefore = signal<number | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly statusLabels = statusLabels;
  protected readonly kinds = { Related: 'Relacionada', Duplicate: 'Duplicada' };
  protected code = '';
  protected kind: RelationKind = 'Related';

  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);
  private request = 0;

  ngOnChanges() {
    this.code = '';
    this.kind = 'Related';
    this.links.set([]);
    this.nextBefore.set(null);
    void this.load();
  }

  protected async load(append = false) {
    const request = ++this.request;
    this.error.set('');
    this.loading.set(true);
    try {
      const result = await this.api.relations(this.incidentId(), append ? this.nextBefore() : null);
      if (this.request !== request) return;
      this.links.update((items) => append ? [...items, ...result.items] : result.items);
      this.nextBefore.set(result.nextBefore);
    } catch (error) {
      if (this.request === request) await this.showError(error, 'No se pudieron cargar las relaciones.');
    } finally {
      if (this.request === request) this.loading.set(false);
    }
  }

  protected async link() {
    if (this.saving() || !this.code.trim()) return;
    const id = this.incidentId();
    this.error.set('');
    this.saving.set(true);
    try {
      await this.api.link(id, this.code.trim(), this.kind);
      if (this.incidentId() !== id) return;
      this.code = '';
      this.changed.emit();
      await this.load();
    } catch (error) {
      if (this.incidentId() !== id) return;
      if (failureStatus(error) === 409) {
        await this.load();
        this.error.set('Estas incidencias ya están vinculadas.');
      } else {
        await this.showError(error, 'No se pudo guardar la relación.');
      }
    } finally {
      this.saving.set(false);
    }
  }

  private async showError(error: unknown, fallback: string) {
    if (failureStatus(error) === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    const status = failureStatus(error);
    if (status === 404) {
      this.error.set('No se encontró una incidencia disponible para ese código.');
    } else {
      this.error.set(failureMessage(error, fallback));
    }
  }
}
