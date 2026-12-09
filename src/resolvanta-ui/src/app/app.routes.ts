import { Routes } from '@angular/router';
import { HomePage } from './home';
import { AccessPage } from './access/access-page';
import { AccountPage } from './access/account-page';
import { IncidentSession } from './incidents/incident-session';
import { IncidentWorkspace } from './incidents/incident-workspace';

export const routes: Routes = [
  { path: '', pathMatch: 'full', component: HomePage },
  { path: 'acceder', component: AccessPage, data: { mode: 'login' } },
  { path: 'activar', component: AccessPage, data: { mode: 'activate' } },
  { path: 'recuperar', component: AccessPage, data: { mode: 'recover' } },
  { path: 'restablecer', component: AccessPage, data: { mode: 'reset' } },
  { path: 'cuenta', component: AccountPage },
  {
    path: 'incidencias',
    component: IncidentWorkspace,
    providers: [IncidentSession],
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./incidents/incident-list').then((m) => m.IncidentList) },
      { path: 'nueva', loadComponent: () => import('./incidents/incident-create').then((m) => m.IncidentCreate) },
      { path: 'tablero', loadComponent: () => import('./incidents/incident-board').then((m) => m.IncidentBoard) },
      { path: 'panel', loadComponent: () => import('./incidents/incident-summary').then((m) => m.IncidentSummary) },
      { path: 'avisos', loadComponent: () => import('./incidents/incident-notifications').then((m) => m.IncidentNotifications) },
      {
        path: 'conocimiento',
        children: [
          { path: '', pathMatch: 'full', loadComponent: () => import('./knowledge/article-library').then((m) => m.ArticleLibrary) },
          { path: 'gestion', pathMatch: 'full', data: { management: true },
            loadComponent: () => import('./knowledge/article-library').then((m) => m.ArticleLibrary) },
          { path: 'gestion/nuevo', loadComponent: () => import('./knowledge/article-editor').then((m) => m.ArticleEditor) },
          { path: 'gestion/:articleId', loadComponent: () => import('./knowledge/article-editor').then((m) => m.ArticleEditor) },
          { path: ':articleId', loadComponent: () => import('./knowledge/article-reader').then((m) => m.ArticleReader) },
        ],
      },
      { path: 'evaluacion-ia', loadComponent: () => import('./incidents/ai-evaluation').then((m) => m.AiEvaluation) },
      { path: 'administracion', loadComponent: () => import('./admin/administration').then((m) => m.Administration) },
      { path: ':id', loadComponent: () => import('./incidents/incident-detail').then((m) => m.IncidentDetail) },
    ],
  },
  { path: '**', redirectTo: '' },
];
