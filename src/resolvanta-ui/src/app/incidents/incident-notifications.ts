import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { IncidentApi, IncidentNotification } from './incident-api';
import { failureStatus, statusLabels } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [DatePipe, RouterLink],
  templateUrl: './incident-notifications.html',
  styleUrls: ['./incident-ui.css', './incident-notifications.css'],
})
export class IncidentNotifications implements OnInit {
  protected readonly items = signal<IncidentNotification[]>([]);
  protected readonly nextBefore = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly reading = signal<string | null>(null);
  protected readonly error = signal('');
  protected readonly session = inject(IncidentSession);
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  ngOnInit() {
    void this.load();
  }

  protected label(item: IncidentNotification) {
    switch (item.kind) {
      case 'Assigned': return 'Te han asignado la incidencia';
      case 'Reply': return 'Nueva respuesta';
      case 'StatusChanged': return item.status ? 'Estado actualizado a ' + statusLabels[item.status] : 'Estado actualizado';
    }
  }

  protected async load(append = false) {
    if (this.loading() || this.reading()) return;
    this.error.set('');
    this.loading.set(true);
    try {
      const result = await this.api.notifications(append ? this.nextBefore() : null);
      this.items.update((items) => append ? [...items, ...result.items] : result.items);
      this.nextBefore.set(result.nextBefore);
      if (!append) void this.session.refreshUnread();
    } catch (error) {
      await this.showError(error, 'No se pudieron cargar los avisos.');
    } finally {
      this.loading.set(false);
    }
  }

  protected async markRead(item: IncidentNotification) {
    if (item.readAt || this.reading() || this.loading()) return;
    this.error.set('');
    this.reading.set(item.id);
    try {
      await this.api.markNotificationRead(item.id);
      const readAt = new Date().toISOString();
      this.items.update((items) => items.map((row) => row.id === item.id ? { ...row, readAt } : row));
      void this.session.refreshUnread();
    } catch (error) {
      await this.showError(error, 'No se pudo marcar el aviso. Actualiza la lista e inténtalo de nuevo.');
    } finally {
      this.reading.set(null);
    }
  }

  private async showError(error: unknown, fallback: string) {
    if (failureStatus(error) === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(fallback);
  }
}
