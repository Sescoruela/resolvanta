import { Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { IncidentApi, IncidentSummary as Summary } from './incident-api';
import { failureStatus, statusLabels } from './incident-labels';

@Component({
  templateUrl: './incident-summary.html',
  styleUrls: ['./incident-ui.css', './incident-summary.css'],
})
export class IncidentSummary implements OnInit {
  protected readonly summary = signal<Summary | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly statusLabels = statusLabels;
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);

  ngOnInit() {
    void this.load();
  }

  protected async load() {
    this.error.set('');
    this.loading.set(true);
    try {
      this.summary.set(await this.api.summary());
    } catch (error) {
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.error.set('No se pudo cargar el panel.');
    } finally {
      this.loading.set(false);
    }
  }

  protected formatDuration(seconds: number) {
    const [unit, divisor]: [string, number] = seconds >= 86400 ? ['day', 86400]
      : seconds >= 3600 ? ['hour', 3600]
      : seconds >= 60 ? ['minute', 60]
      : ['second', 1];
    return new Intl.NumberFormat('es-ES', {
      style: 'unit', unit, unitDisplay: 'long', maximumFractionDigits: 1,
    }).format(seconds / divisor);
  }
}
