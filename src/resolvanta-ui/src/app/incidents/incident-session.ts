import { computed, inject, Injectable, signal } from '@angular/core';
import { AccountSession } from '../access/access-api';
import { IncidentApi } from './incident-api';

@Injectable()
export class IncidentSession {
  readonly user = signal<AccountSession | null>(null);
  readonly unreadNotifications = signal<number | null>(null);
  readonly technician = computed(() => this.hasInternalRole('Technician'));
  readonly admin = computed(() => this.hasInternalRole('Administrator'));
  readonly canOpen = computed(() => {
    const user = this.user();
    return !!user && (user.clientCompanyId ? user.roles.includes('Client')
      : this.technician() || user.roles.includes('Employee'));
  });
  readonly heading = computed(() => this.technician() ? 'Bandeja técnica'
    : this.admin() ? 'Bandeja de asignación' : 'Incidencias');

  private readonly api = inject(IncidentApi);
  private unreadRequest = 0;

  async refreshUnread() {
    if (!this.user()) return;
    const request = ++this.unreadRequest;
    try {
      const { unread } = await this.api.unreadNotifications();
      if (request === this.unreadRequest) this.unreadNotifications.set(unread);
    } catch {
      if (request === this.unreadRequest) this.unreadNotifications.set(null);
    }
  }

  private hasInternalRole(role: string): boolean {
    const user = this.user();
    return !!user && !user.clientCompanyId && user.roles.includes(role);
  }
}
