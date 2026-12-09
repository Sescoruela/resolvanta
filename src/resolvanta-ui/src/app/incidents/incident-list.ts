import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Incident, IncidentApi, IncidentFilters } from './incident-api';
import { failureMessage, failureStatus, priorities, priorityLabels, statuses, statusLabels } from './incident-labels';
import { IncidentSession } from './incident-session';

const blankFilters: IncidentFilters = { q: '', status: '', priority: '', assignment: '' };

@Component({
  imports: [DatePipe, FormsModule, RouterLink],
  templateUrl: './incident-list.html',
  styleUrls: ['./incident-ui.css', './incident-list.css'],
})
export class IncidentList implements OnInit {
  protected readonly session = inject(IncidentSession);
  protected readonly tickets = signal<Incident[]>([]);
  protected readonly next = signal<number | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly statuses = statuses;
  protected readonly priorities = priorities;
  protected readonly statusLabels = statusLabels;
  protected readonly priorityLabels = priorityLabels;
  protected draft: IncidentFilters = { ...blankFilters };
  private applied: IncidentFilters = { ...blankFilters };
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  ngOnInit() {
    void this.search();
  }

  protected search() {
    this.applied = { ...this.draft, q: this.draft.q.trim() };
    this.tickets.set([]);
    this.next.set(null);
    return this.fetch(null);
  }

  protected clear() {
    this.draft = { ...blankFilters };
    return this.search();
  }

  protected loadMore() {
    const cursor = this.next();
    if (cursor !== null) return this.fetch(cursor);
    return Promise.resolve();
  }

  private async fetch(before: number | null) {
    this.loading.set(true);
    this.error.set('');
    try {
      const result = await this.api.list(this.applied, before);
      this.tickets.update((current) => [...current, ...result.items]);
      this.next.set(result.nextBefore);
    } catch (error) {
      if (failureStatus(error) === 401) await this.router.navigateByUrl('/acceder');
      else this.error.set(failureMessage(error, 'No se pudieron cargar las incidencias.'));
    } finally {
      this.loading.set(false);
    }
  }
}
