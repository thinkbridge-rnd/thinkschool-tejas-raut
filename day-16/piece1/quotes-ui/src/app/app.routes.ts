import { Routes } from '@angular/router';
import { authGuard } from './auth.guard';

// Every page is lazy loaded: its code is downloaded the first time its route is opened.
export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'quotes' },
  { path: 'quotes', loadComponent: () => import('./quote-list').then((m) => m.QuoteList) },
  {
    path: 'quotes/:id',
    canActivate: [authGuard],
    loadComponent: () => import('./quote-detail').then((m) => m.QuoteDetail),
  },
  { path: 'login', loadComponent: () => import('./login').then((m) => m.Login) },
];
