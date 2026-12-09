import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { OffsetPage } from '../incidents/incident-api';

export type AccountRole = 'Client' | 'Employee' | 'Technician' | 'Administrator';
export const roleNames: Record<AccountRole, string> = {
  Client: 'Cliente', Employee: 'Empleado interno', Technician: 'Técnico', Administrator: 'Administrador',
};
export const staffRoles: AccountRole[] = ['Employee', 'Technician', 'Administrator'];

export interface CompanyRow {
  id: string;
  name: string;
  isActive: boolean;
}

export interface UserRow {
  id: string;
  name: string;
  email: string;
  roles: AccountRole[];
  status: 'PendingActivation' | 'Active' | 'Disabled';
  companyName: string | null;
  clientCompanyId: string | null;
  companyActive: boolean | null;
  invitationSentAt: string | null;
}

export interface CategoryRow {
  id: string;
  name: string;
  isActive: boolean;
  version: number;
}

@Injectable({ providedIn: 'root' })
export class AdminApi {
  private readonly http = inject(HttpClient);
  private readonly root = '/api/admin';

  companies(q: string, offset = 0, activeOnly = false) {
    return this.page<CompanyRow>('clientes', q, offset, activeOnly ? { active: true } : {});
  }

  users(q: string, offset = 0) {
    return this.page<UserRow>('usuarios', q, offset);
  }

  categories(q: string, offset = 0) {
    return this.page<CategoryRow>('categorias', q, offset);
  }

  createCompany(name: string) {
    return this.write('clientes', { name });
  }

  setCompanyState(id: string, active: boolean) {
    return this.write('clientes/' + id + '/estado', { active });
  }

  invite(payload: { name: string; email: string; clientCompanyId: string | null; roles: AccountRole[] }) {
    return this.write<{ invitationSent: boolean }>('usuarios', payload);
  }

  setRoles(id: string, roles: AccountRole[]) {
    return this.write('usuarios/' + id + '/roles', { roles });
  }

  resend(id: string) {
    return this.write('usuarios/' + id + '/reenviar', {});
  }

  disable(id: string) {
    return this.write('usuarios/' + id + '/desactivar', {});
  }

  reactivate(id: string) {
    return this.write<{ invitationSent: boolean }>('usuarios/' + id + '/reactivar', {});
  }

  createCategory(name: string) {
    return this.write('categorias', { name });
  }

  editCategory(row: CategoryRow, name: string, active: boolean) {
    return this.write('categorias/' + row.id, { name, active, version: row.version });
  }

  private page<T>(path: string, q: string, offset: number, filters: Record<string, boolean> = {}) {
    return firstValueFrom(this.http.get<OffsetPage<T>>(this.root + '/' + path, { params: { q, offset, ...filters } }));
  }

  private async write<T = void>(path: string, body: object) {
    await firstValueFrom(this.http.get('/api/auth/csrf', { responseType: 'text' }));
    return firstValueFrom(this.http.post<T>(this.root + '/' + path, body));
  }
}
