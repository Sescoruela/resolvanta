import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { AiEvaluationReport, AiPeriod, IncidentApi } from './incident-api';
import { failureStatus } from './incident-labels';
import { IncidentSession } from './incident-session';

@Component({
  imports: [DatePipe, DecimalPipe],
  templateUrl: './ai-evaluation.html',
  styleUrls: ['./incident-ui.css', './ai-evaluation.css'],
})
export class AiEvaluation implements OnInit {
  protected readonly period = signal<AiPeriod>(7);
  protected readonly report = signal<AiEvaluationReport | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly session = inject(IncidentSession);
  private readonly api = inject(IncidentApi);
  private readonly router = inject(Router);
  private request = 0;

  ngOnInit() {
    if (this.session.technician()) void this.load(7);
  }

  protected async load(days: AiPeriod) {
    const request = ++this.request;
    this.period.set(days);
    this.report.set(null);
    this.error.set('');
    this.loading.set(true);
    try {
      const report = await this.api.aiEvaluation(days);
      if (request === this.request) this.report.set(report);
    } catch (error) {
      if (request !== this.request) return;
      if (failureStatus(error) === 401) {
        await this.router.navigateByUrl('/acceder');
        return;
      }
      this.error.set('No se pudo cargar la evaluación.');
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
}
