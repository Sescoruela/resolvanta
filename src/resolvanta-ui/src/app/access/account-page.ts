import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AccessApi, AccountSession } from './access-api';

@Component({
  imports: [RouterLink],
  styleUrl: './access-page.css',
  template: `
    <main>
      <a routerLink="/">Resolvanta</a>
      <h1>Mi cuenta</h1>
      @if (session(); as user) {
        <p>{{ user.name }}</p>
        <p>{{ user.email }}</p>
        <p><a routerLink="/incidencias">Ir a incidencias</a></p>
        @if (companyName(); as company) {
          <p>{{ company }}</p>
        }
        <button type="button" [disabled]="closing()" (click)="logout()">Cerrar sesión</button>
      }
      @if (error()) {
        <p role="alert">{{ error() }}</p>
      }
    </main>
  `,
})
export class AccountPage implements OnInit {
  private readonly api = inject(AccessApi);
  private readonly router = inject(Router);
  protected readonly session = signal<AccountSession | null>(null);
  protected readonly companyName = signal<string | null>(null);
  protected readonly closing = signal(false);
  protected readonly error = signal('');

  async ngOnInit(): Promise<void> {
    try {
      const session = await this.api.session();
      this.session.set(session);
      if (session.clientCompanyId) {
        const company = await this.api.company(session.clientCompanyId);
        this.companyName.set(company.name);
      }
    } catch (failure) {
      await this.onFailure(failure, 'No se pudo cargar la cuenta.');
    }
  }

  protected async logout(): Promise<void> {
    this.closing.set(true);
    try {
      await this.api.change('logout', {});
      await this.router.navigateByUrl('/acceder');
    } catch (failure) {
      await this.onFailure(failure, 'No se pudo cerrar la sesión.');
    } finally {
      this.closing.set(false);
    }
  }

  private async onFailure(failure: unknown, message: string): Promise<void> {
    if (failure instanceof HttpErrorResponse && failure.status === 401) {
      await this.router.navigateByUrl('/acceder');
      return;
    }
    this.error.set(message);
  }
}
