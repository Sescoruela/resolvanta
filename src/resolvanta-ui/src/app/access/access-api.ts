import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface AccountSession {
  id: string;
  name: string;
  email: string;
  roles: string[];
  clientCompanyId: string | null;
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

  company(id: string): Promise<{ id: string; name: string }> {
    return firstValueFrom(this.http.get<{ id: string; name: string }>(`/api/clientes/${id}`));
  }
}
