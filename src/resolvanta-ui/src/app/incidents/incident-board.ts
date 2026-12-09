import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Incident, IncidentApi, Status } from './incident-api';
import { failureMessage, failureStatus, statusLabels, statuses, transitionDetailLabel, transitions } from './incident-labels';
import { IncidentSession } from './incident-session';

interface Column {
  status: Status;
  items: Incident[];
  nextBefore: number | null;
  loading: boolean;
  error: string;
}

interface StateChange {
  ticket: Incident;
  target: Status;
  label: string;
}

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './incident-board.html',
  styleUrls: ['./incident-ui.css', './incident-board.css'],
})
export class IncidentBoard implements OnInit {
  protected readonly columns = signal<Column[]>(statuses.map((status) => ({
    status, items: [], nextBefore: null, loading: false, error: '',
  })));
  protected readonly session = inject(IncidentSession);
  protected readonly statusLabels = statusLabels;
  protected readonly transitions = transitions;
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly message = signal('');
  protected pending: StateChange | null = null;
  protected detail = '';

  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);
  private readonly requestByState = new Map<Status, number>();

  ngOnInit() {
    void this.refresh();
  }

  protected refresh() {
    return Promise.all(this.columns().map((column) => this.load(column)));
  }

  protected async load(column: Column, append = false) {
    const { status } = column;
    const request = (this.requestByState.get(status) ?? 0) + 1;
    this.requestByState.set(status, request);
    this.update(status, { loading: true, error: '' });
    try {
      const page = await this.api.list({ status, q: '', priority: '', assignment: '' },
        append ? column.nextBefore : null, 10);
      if (this.requestByState.get(status) !== request) return;
      this.update(status, {
        items: append ? [...column.items, ...page.items] : page.items, nextBefore: page.nextBefore,
      });
    } catch (error) {
      if (this.requestByState.get(status) !== request) return;
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.update(status, { error: 'No se pudo cargar esta columna.' });
    } finally {
      if (this.requestByState.get(status) === request) this.update(status, { loading: false });
    }
  }

  protected select(ticket: Incident, target: Status) {
    this.detail = '';
    this.error.set('');
    this.message.set('');
    const change = { ticket, target, label: transitionDetailLabel(ticket.status, target) };
    this.pending = change.label ? change : null;
    if (!change.label) void this.save(change);
  }

  protected confirm() {
    if (this.pending && this.detail.trim()) void this.save(this.pending);
  }

  private async save(change: StateChange) {
    if (this.saving()) return;

    const { ticket, target } = change;
    this.saving.set(true);
    this.error.set('');
    try {
      await this.api.change(ticket.id, 'estado', {
        version: ticket.version, status: target, detail: this.detail.trim(),
      });
      this.pending = null;
      this.message.set(ticket.code + ' ahora está en ' + statusLabels[target] + '.');
      await Promise.all(this.columns()
        .filter((column) => column.status === ticket.status || column.status === target)
        .map((column) => this.load(column)));
    } catch (error) {
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      if (failureStatus(error) === 409) {
        this.pending = null;
        this.error.set('La incidencia ha cambiado. El tablero se está actualizando.');
        await this.refresh();
        this.error.set('La incidencia ha cambiado. Selecciona de nuevo la acción.');
        return;
      }
      this.error.set(failureMessage(error, 'No se pudo cambiar el estado.'));
    } finally {
      this.saving.set(false);
    }
  }

  private update(status: Status, patch: Partial<Column>) {
    this.columns.update((columns) => columns.map((column) => column.status === status ? { ...column, ...patch } : column));
  }
}
