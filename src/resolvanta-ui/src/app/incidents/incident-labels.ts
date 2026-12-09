import { HttpErrorResponse } from '@angular/common/http';
import { Level, Priority, Status } from './incident-api';

export const statusLabels = {
  New: 'Nueva',
  InProgress: 'En curso',
  WaitingForRequester: 'Pendiente del solicitante',
  Resolved: 'Resuelta',
  Closed: 'Cerrada',
  Cancelled: 'Cancelada',
} satisfies Record<Status, string>;

export const levelLabels = { Low: 'Bajo', Medium: 'Medio', High: 'Alto' } satisfies Record<Level, string>;
export const priorityLabels = {
  Low: 'Baja', Medium: 'Media', High: 'Alta', Critical: 'Crítica',
} satisfies Record<Priority, string>;
export const statuses = Object.keys(statusLabels) as Status[];
export const priorities = Object.keys(priorityLabels) as Priority[];
export const levels = Object.keys(levelLabels) as Level[];
export const activeStatuses: readonly Status[] = ['New', 'InProgress', 'WaitingForRequester'];

export const transitions: Record<Status, Status[]> = {
  New: ['InProgress', 'Cancelled'],
  InProgress: ['WaitingForRequester', 'Resolved', 'Cancelled'],
  WaitingForRequester: ['InProgress', 'Cancelled'],
  Resolved: ['Closed', 'InProgress'],
  Closed: ['InProgress'],
  Cancelled: [],
};

export function transitionDetailLabel(from: Status | undefined, target: Status | ''): string {
  switch (target) {
    case 'WaitingForRequester': return 'Información que necesitas';
    case 'Resolved': return 'Solución';
    case 'Closed': return 'Confirmación del cierre';
    case 'Cancelled': return 'Motivo de cancelación';
    case 'InProgress': return from === 'Resolved' || from === 'Closed' ? 'Motivo de reapertura' : '';
    default: return '';
  }
}

export function failureStatus(error: unknown): number {
  return error instanceof HttpErrorResponse ? error.status : 0;
}

export function failureMessage(error: unknown, fallback: string): string {
  switch (failureStatus(error)) {
    case 400: return 'Revisa los valores del formulario y vuelve a intentarlo.';
    case 403: return 'Tu cuenta no tiene permiso para esta acción.';
    case 404: return 'La incidencia no está disponible para tu cuenta.';
    case 409: return 'La incidencia ha cambiado. Actualiza la vista y revisa tu acción.';
    default: return fallback;
  }
}
