import { Location } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AccessApi } from './access-api';

type Mode = 'login' | 'activate' | 'recover' | 'reset';

const modes = {
  login: { title: 'Acceder', action: 'Entrar', endpoint: 'login' },
  activate: { title: 'Activar cuenta', action: 'Activar cuenta', endpoint: 'activar' },
  recover: { title: 'Recuperar contraseña', action: 'Enviar enlace', endpoint: 'recuperar' },
  reset: { title: 'Restablecer contraseña', action: 'Guardar contraseña', endpoint: 'restablecer' },
};

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './access-page.html',
  styleUrl: './access-page.css',
})
export class AccessPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AccessApi);
  protected readonly mode = this.route.snapshot.data['mode'] as Mode;
  protected readonly view = modes[this.mode];
  protected readonly requiresLink = this.mode === 'activate' || this.mode === 'reset';
  private readonly params = new URLSearchParams(this.route.snapshot.fragment ?? '');
  protected readonly invalidLink = this.requiresLink && (!this.params.get('id') || !this.params.get('token'));
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly error = signal('');
  protected email = '';
  protected password = '';

  constructor() {
    if (this.requiresLink && this.route.snapshot.fragment) {
      const location = inject(Location);
      location.replaceState('/' + this.view.endpoint, '', location.getState());
    }
  }

  protected async submit(): Promise<void> {
    if (this.busy() || this.invalidLink)
      return;

    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    const payload = this.requiresLink
      ? { id: this.params.get('id'), token: this.params.get('token'), password: this.password }
      : { email: this.email, password: this.password };

    try {
      await this.api.change(this.view.endpoint, payload);
      if (this.mode === 'recover') {
        this.message.set('Si la cuenta puede recuperar el acceso, recibirás un correo.');
      } else {
        await this.router.navigateByUrl(this.mode === 'login' ? '/incidencias' : '/acceder');
      }
    } catch (failure) {
      this.error.set(this.describeError(failure));
    } finally {
      this.password = '';
      this.busy.set(false);
    }
  }

  private describeError(failure: unknown): string {
    if (failure instanceof HttpErrorResponse) {
      if (failure.status === 429)
        return 'Hay demasiados intentos. Espera un minuto y vuelve a probar.';
      if (this.mode === 'login' && failure.status === 401)
        return 'Comprueba el correo y la contraseña y que la cuenta esté activada.';
      const codes = failure.error?.errors;
      if (Array.isArray(codes) && codes.some((code) => typeof code === 'string' && code.startsWith('Password')))
        return 'Usa al menos 12 caracteres, con mayúscula, minúscula, número y símbolo.';
      if (this.requiresLink && failure.status === 400)
        return 'El enlace ha caducado o ya se utilizó. Solicita uno nuevo.';
    }

    return 'No se pudo completar la solicitud. Inténtalo de nuevo.';
  }
}
