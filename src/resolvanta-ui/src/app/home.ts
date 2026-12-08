import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  imports: [RouterLink],
  styleUrl: './app.css',
  template: `
    <main>
      <h1>Resolvanta</h1>
      <p>Tu soporte, bajo control.</p>
      <p>Incidencias, conocimiento y asistencia de IA en tu propia infraestructura.</p>
      <a routerLink="/acceder">Acceder</a>
    </main>
  `,
})
export class HomePage {}
