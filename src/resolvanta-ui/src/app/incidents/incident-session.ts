import { computed, Injectable, signal } from '@angular/core';
import { AccountSession } from '../access/access-api';

@Injectable()
export class IncidentSession {
  readonly user = signal<AccountSession | null>(null);
  readonly technician = computed(() => this.hasInternalRole('Technician'));
  readonly admin = computed(() => this.hasInternalRole('Administrator'));
  readonly canOpen = computed(() => {
    const user = this.user();
    return !!user && (user.clientCompanyId ? user.roles.includes('Client')
      : this.technician() || user.roles.includes('Employee'));
  });
  readonly heading = computed(() => this.technician() ? 'Bandeja técnica'
    : this.admin() ? 'Bandeja de asignación' : 'Incidencias');

  private hasInternalRole(role: string): boolean {
    const user = this.user();
    return !!user && !user.clientCompanyId && user.roles.includes(role);
  }
}
