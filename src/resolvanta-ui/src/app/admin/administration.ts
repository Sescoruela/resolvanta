import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { failureStatus } from '../incidents/incident-labels';
import { IncidentSession } from '../incidents/incident-session';
import { AccountRole, AdminApi, CategoryRow, CompanyRow, roleNames, staffRoles, UserRow } from './admin-api';

type Pane = 'companies' | 'users' | 'categories';

@Component({
  imports: [FormsModule],
  templateUrl: './administration.html',
  styleUrls: ['../incidents/incident-ui.css', './administration.css'],
})
export class Administration implements OnInit {
  protected readonly session = inject(IncidentSession);
  protected readonly pane = signal<Pane>('companies');
  protected readonly companies = signal<CompanyRow[]>([]);
  protected readonly users = signal<UserRow[]>([]);
  protected readonly categories = signal<CategoryRow[]>([]);
  protected readonly next = signal<number | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly message = signal('');
  protected readonly roleNames = roleNames;
  protected readonly staffRoles = staffRoles;
  protected readonly statuses = { PendingActivation: 'Pendiente de activación', Active: 'Activa', Disabled: 'Desactivada' };

  protected searchText = '';
  protected companyName = '';
  protected categoryName = '';
  protected categoryEdit: CategoryRow | null = null;
  protected categoryDraft = '';

  protected inviting = false;
  protected inviteName = '';
  protected inviteEmail = '';
  protected inviteKind = 'internal';
  protected inviteCompany = '';
  protected inviteRoles: AccountRole[] = ['Employee'];
  protected companySearch = '';
  protected readonly companyChoices = signal<CompanyRow[]>([]);
  protected readonly findingCompanies = signal(false);

  protected editingUser: UserRow | null = null;
  protected editedRoles: AccountRole[] = [];
  protected confirmation: { label: string; action: () => void } | null = null;

  private term = '';
  private request = 0;
  private readonly api = inject(AdminApi);
  private readonly router = inject(Router);

  ngOnInit() {
    if (this.session.admin()) void this.load();
  }

  protected select(pane: Pane) {
    if (this.busy() || this.pane() === pane) return;
    this.pane.set(pane);
    this.searchText = '';
    this.term = '';
    this.message.set('');
    this.confirmation = null;
    this.editingUser = null;
    this.categoryEdit = null;
    void this.load();
  }

  protected search() {
    this.term = this.searchText.trim();
    return this.load();
  }

  protected async load(append = false) {
    const request = ++this.request;
    const offset = append ? this.next() ?? 0 : 0;
    this.error.set('');
    this.loading.set(true);
    if (!append) this.next.set(null);
    try {
      switch (this.pane()) {
        case 'companies': {
          const page = await this.api.companies(this.term, offset);
          if (request !== this.request) return;
          this.companies.update((rows) => append ? [...rows, ...page.items] : page.items);
          this.next.set(page.nextOffset);
          break;
        }
        case 'users': {
          const page = await this.api.users(this.term, offset);
          if (request !== this.request) return;
          this.users.update((rows) => append ? [...rows, ...page.items] : page.items);
          this.next.set(page.nextOffset);
          break;
        }
        case 'categories': {
          const page = await this.api.categories(this.term, offset);
          if (request !== this.request) return;
          this.categories.update((rows) => append ? [...rows, ...page.items] : page.items);
          this.next.set(page.nextOffset);
          break;
        }
      }
    } catch (error) {
      if (request === this.request) await this.showError(error, 'No se pudo cargar el listado.');
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  protected createCompany() {
    if (!this.companyName.trim()) return;
    void this.submit(async () => {
      await this.api.createCompany(this.companyName.trim());
      this.companyName = '';
      return 'Empresa creada.';
    });
  }

  protected toggleCompany(row: CompanyRow) {
    const action = () => void this.submit(async () => {
      await this.api.setCompanyState(row.id, !row.isActive);
      return row.isActive ? 'Empresa desactivada.' : 'Empresa reactivada.';
    });
    if (row.isActive) {
      this.confirmation = { label: 'Desactivar ' + row.name + ' y cerrar sus sesiones', action };
    } else action();
  }

  protected async findCompanies() {
    if (this.findingCompanies()) return;
    this.findingCompanies.set(true);
    try {
      const result = await this.api.companies(this.companySearch.trim(), 0, true);
      this.companyChoices.set(result.items);
      if (!result.items.some((row) => row.id === this.inviteCompany)) this.inviteCompany = '';
    } catch (error) {
      await this.showError(error, 'No se pudieron cargar las empresas activas.');
    } finally {
      this.findingCompanies.set(false);
    }
  }

  protected chooseKind(kind: string) {
    this.inviteKind = kind;
    if (kind === 'customer') void this.findCompanies();
  }

  protected setRole(role: AccountRole, checked: boolean, editing = false) {
    const roles = editing ? this.editedRoles : this.inviteRoles;
    const updated = checked ? [...roles, role] : roles.filter((value) => value !== role);
    if (editing) this.editedRoles = updated;
    else this.inviteRoles = updated;
  }

  protected invite() {
    if (!this.inviteName.trim() || !this.inviteEmail.trim()) return;
    const customer = this.inviteKind === 'customer';
    if (customer ? !this.inviteCompany : !this.inviteRoles.length) return;
    void this.submit(async () => {
      const result = await this.api.invite({
        name: this.inviteName.trim(), email: this.inviteEmail.trim(),
        clientCompanyId: customer ? this.inviteCompany : null, roles: customer ? ['Client'] : this.inviteRoles,
      });
      this.inviting = false;
      this.inviteName = '';
      this.inviteEmail = '';
      this.inviteCompany = '';
      return result.invitationSent ? 'Invitación enviada.' : 'Cuenta creada. Puedes reenviar la invitación.';
    });
  }

  protected editRoles(row: UserRow) {
    this.editingUser = row;
    this.editedRoles = [...row.roles];
  }

  protected saveRoles() {
    const user = this.editingUser;
    if (!user || !this.editedRoles.length) return;
    void this.submit(async () => {
      await this.api.setRoles(user.id, this.editedRoles);
      this.editingUser = null;
      return 'Roles actualizados.';
    });
  }

  protected resend(user: UserRow) {
    void this.submit(async () => {
      await this.api.resend(user.id);
      return 'Enlace de activación enviado.';
    });
  }

  protected toggleUser(user: UserRow) {
    if (user.status === 'Disabled') {
      void this.submit(async () => {
        const result = await this.api.reactivate(user.id);
        return result.invitationSent ? 'Se envió un enlace nuevo de activación.' : 'Cuenta pendiente de activación. Puedes reenviar el enlace.';
      });
      return;
    }
    this.confirmation = { label: 'Desactivar la cuenta de ' + user.name, action: () => void this.submit(async () => {
      await this.api.disable(user.id);
      return 'Cuenta desactivada.';
    }) };
  }

  protected createCategory() {
    if (!this.categoryName.trim()) return;
    void this.submit(async () => {
      await this.api.createCategory(this.categoryName.trim());
      this.categoryName = '';
      return 'Categoría creada.';
    });
  }

  protected editCategory(row: CategoryRow) {
    this.categoryEdit = row;
    this.categoryDraft = row.name;
  }

  protected saveCategory(row: CategoryRow, name: string, active: boolean) {
    if (!name.trim()) return;
    void this.submit(async () => {
      await this.api.editCategory(row, name.trim(), active);
      this.categoryEdit = null;
      return 'Categoría actualizada.';
    });
  }

  protected confirm() {
    const confirmation = this.confirmation;
    this.confirmation = null;
    confirmation?.action();
  }

  private async submit(action: () => Promise<string>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    try {
      this.message.set(await action());
      await this.load();
    } catch (error) {
      await this.showError(error, 'No se pudo guardar el cambio.');
    } finally {
      this.busy.set(false);
    }
  }

  private async showError(error: unknown, fallback: string) {
    const status = failureStatus(error);
    if (status === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(status === 409 ? 'La operación entra en conflicto con el estado actual. Revisa los datos y vuelve a intentarlo.'
      : status === 400 ? 'Revisa los datos del formulario.'
        : status === 503 ? 'El correo no está disponible. Puedes reintentar el envío.' : fallback);
  }
}
