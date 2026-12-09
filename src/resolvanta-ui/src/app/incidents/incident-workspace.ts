import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { timer } from 'rxjs';
import { AccessApi } from '../access/access-api';
import { failureStatus } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './incident-workspace.html',
  styleUrls: ['./incident-ui.css', './incident-workspace.css'],
})
export class IncidentWorkspace implements OnInit {
  protected readonly session = inject(IncidentSession);
  protected readonly loading = signal(true);
  protected readonly leaving = signal(false);
  protected readonly error = signal('');
  private readonly access = inject(AccessApi);
  private readonly router = inject(Router);
  private readonly destroy = inject(DestroyRef);

  ngOnInit() {
    void this.load();
    timer(30_000, 30_000).pipe(takeUntilDestroyed(this.destroy))
      .subscribe(() => void this.session.refreshUnread());
  }

  protected async load() {
    this.loading.set(true);
    this.error.set('');
    try {
      this.session.user.set(await this.access.session());
      void this.session.refreshUnread();
    } catch (error) {
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
      } else {
        this.error.set('No se pudo cargar tu sesión.');
      }
    } finally {
      this.loading.set(false);
    }
  }

  protected async logout() {
    this.leaving.set(true);
    try {
      await this.access.change('logout', {});
      await this.router.navigateByUrl('/acceder');
    } catch (error) {
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
      } else {
        this.error.set('No se pudo cerrar la sesión.');
      }
    } finally {
      this.leaving.set(false);
    }
  }
}
