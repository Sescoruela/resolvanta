import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { IncidentApi } from './incident-api';
import { failureMessage, failureStatus } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './incident-create.html',
  styleUrl: './incident-ui.css',
})
export class IncidentCreate {
  protected readonly session = inject(IncidentSession);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected title = '';
  protected description = '';
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  protected async submit() {
    if (this.saving()) return;

    this.saving.set(true);
    this.error.set('');
    try {
      const result = await this.api.create({ title: this.title.trim(), description: this.description.trim() });
      await this.router.navigate(['/incidencias', result.id]);
    } catch (error) {
      if (failureStatus(error) === 401) await this.router.navigateByUrl('/acceder');
      else this.error.set(failureMessage(error, 'No se pudo abrir la incidencia. Conservamos lo que escribiste.'));
    } finally {
      this.saving.set(false);
    }
  }
}
