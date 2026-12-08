import { Routes } from '@angular/router';
import { HomePage } from './home';
import { AccessPage } from './access/access-page';
import { AccountPage } from './access/account-page';

export const routes: Routes = [
  { path: '', pathMatch: 'full', component: HomePage },
  { path: 'acceder', component: AccessPage, data: { mode: 'login' } },
  { path: 'activar', component: AccessPage, data: { mode: 'activate' } },
  { path: 'recuperar', component: AccessPage, data: { mode: 'recover' } },
  { path: 'restablecer', component: AccessPage, data: { mode: 'reset' } },
  { path: 'cuenta', component: AccountPage },
  { path: '**', redirectTo: '' },
];
