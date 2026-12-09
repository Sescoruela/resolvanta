import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Incident, IncidentApi, Level, Priority, Status } from './incident-api';
import { IncidentConversation } from './incident-conversation';
import { IncidentAi } from './incident-ai';
import { IncidentArticleLinks } from '../knowledge/incident-article-links';
import { IncidentRelations } from './incident-relations';
import { activeStatuses, failureMessage, failureStatus, levelLabels, levels, priorities, priorityLabels, statusLabels, transitionDetailLabel, transitions } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [DatePipe, FormsModule, RouterLink, IncidentConversation, IncidentRelations, IncidentArticleLinks, IncidentAi],
  templateUrl: './incident-detail.html',
  styleUrls: ['./incident-ui.css', './incident-detail.css'],
})
export class IncidentDetail implements OnInit {
  protected readonly session = inject(IncidentSession);
  protected readonly ticket = signal<Incident | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly editing = signal(false);
  protected readonly error = signal('');
  protected readonly conflict = signal(false);
  protected readonly technicians = signal<{ id: string; name: string }[]>([]);
  protected readonly categories = signal<{ id: string; name: string }[] | null>(null);
  protected category = '';
  protected readonly statusLabels = statusLabels;
  protected readonly priorityLabels = priorityLabels;
  protected readonly levelLabels = levelLabels;
  protected readonly levels = levels;
  protected readonly priorities = priorities;
  protected readonly active = computed(() => {
    const current = this.ticket();
    return !!current && activeStatuses.includes(current.status);
  });
  protected readonly canEdit = computed(() => {
    const current = this.ticket();
    return !!current && current.status === 'New' && current.createdById === this.session.user()?.id;
  });
  protected readonly options = computed(() => {
    const current = this.ticket();
    return current && this.session.technician() ? transitions[current.status] : [];
  });
  protected titleDraft = '';
  protected descriptionDraft = '';
  protected assignee = '';
  protected impact: Level = 'Medium';
  protected urgency: Level = 'Medium';
  protected priority: Priority | '' = '';
  protected reason = '';
  protected nextStatus: Status | '' = '';
  protected detail = '';

  private id = '';
  private generation = 0;
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(IncidentApi);
  private readonly destroy = inject(DestroyRef);

  ngOnInit() {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroy)).subscribe((params) => {
      this.id = params.get('id') ?? '';
      this.ticket.set(null);
      this.editing.set(false);
      this.assignee = '';
      this.nextStatus = '';
      this.detail = '';
      this.reason = '';
      void this.refresh();
    });
    if (this.session.admin()) void this.loadTechnicians();
    if (this.session.technician()) void this.loadCategories();
  }

  protected async refresh(syncForms = false) {
    const request = ++this.generation;
    const former = this.ticket();
    this.loading.set(true);
    this.error.set('');
    this.conflict.set(false);
    try {
      const current = await this.api.get(this.id);
      if (request !== this.generation) return;
      this.ticket.set(current);
      if (!former || syncForms) {
        this.category = current.categoryId ?? '';
        this.assignee = current.assigneeId ?? '';
        this.impact = current.impact ?? 'Medium';
        this.urgency = current.urgency ?? 'Medium';
        this.priority = current.priority && current.priority !== current.calculatedPriority ? current.priority : '';
      }
      if (!this.options().includes(this.nextStatus as Status)) this.nextStatus = '';
    } catch (error) {
      if (request === this.generation) await this.showError(error, 'No se pudo cargar la incidencia.');
    } finally {
      if (request === this.generation) this.loading.set(false);
    }
  }

  protected startEdit() {
    const current = this.ticket();
    if (!current) return;
    this.titleDraft = current.title ?? '';
    this.descriptionDraft = current.description ?? '';
    this.editing.set(true);
  }

  protected edit() {
    return this.apply('editar', { title: this.titleDraft.trim(), description: this.descriptionDraft.trim() },
      () => this.editing.set(false));
  }

  protected assign(id: string) {
    return this.apply('asignar', { assigneeId: id });
  }

  protected classify() {
    return this.apply('prioridad', {
      impact: this.impact, urgency: this.urgency, priority: this.priority || null, reason: this.reason.trim(),
    }, () => { this.reason = ''; });
  }

  protected transition() {
    return this.apply('estado', { status: this.nextStatus, detail: this.detail.trim() }, () => {
      this.nextStatus = '';
      this.detail = '';
    });
  }

  protected detailLabel(): string {
    return transitionDetailLabel(this.ticket()?.status, this.nextStatus);
  }

  private async apply(operation: 'asignar' | 'editar' | 'prioridad' | 'estado' | 'categoria', payload: object,
    after?: () => void) {
    const current = this.ticket();
    if (!current || this.saving() || this.loading()) return;
    this.error.set('');
    this.conflict.set(false);
    this.saving.set(true);
    try {
      await this.api.change(current.id, operation, { ...payload, version: current.version });
      after?.();
      await this.refresh(true);
    } catch (error) {
      await this.showError(error, 'No se pudo guardar el cambio. Conservamos lo que escribiste.');
    } finally {
      this.saving.set(false);
    }
  }

  protected categoryIsActive(id: string) {
    return this.categories()?.some((item) => item.id === id) ?? false;
  }

  protected classifyCategory() {
    return this.apply('categoria', { categoryId: this.category || null });
  }

  protected async loadCategories() {
    try {
      this.categories.set(await this.api.categories());
    } catch {
      this.categories.set(null);
    }
  }

  private async loadTechnicians() {
    try {
      this.technicians.set(await this.api.technicians());
    } catch (error) {
      await this.showError(error, 'No se pudo cargar la lista de técnicos.');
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
