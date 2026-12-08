import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface AccountSession {
  name: string;
  email: string;
  roles: string[];
}

@Injectable({ providedIn: 'root' })
export class AccessApi {
  private readonly http = inject(HttpClient);

  async change(path: string, payload: object): Promise<void> {
    await firstValueFrom(this.http.get('/api/auth/csrf', { responseType: 'text' }));
    await firstValueFrom(this.http.post<void>(`/api/auth/${path}`, payload));
  }

  session(): Promise<AccountSession> {
    return firstValueFrom(this.http.get<AccountSession>('/api/auth/session'));
  }
}
