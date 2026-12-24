import { Routes } from '@angular/router';
import { authGuard, roleGuard } from './core/guards';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./pages/login').then((m) => m.LoginPage),
    title: 'Sign in · ClearDesk',
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./shell/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'leave' },
      {
        path: 'leave',
        loadComponent: () => import('./pages/leave').then((m) => m.LeavePage),
        title: 'My leave · ClearDesk',
      },
      {
        path: 'expenses',
        loadComponent: () => import('./pages/expenses').then((m) => m.ExpensesPage),
        title: 'My expenses · ClearDesk',
      },
      {
        path: 'expenses/new',
        loadComponent: () => import('./pages/expense-form').then((m) => m.ExpenseFormPage),
        title: 'New claim · ClearDesk',
      },
      {
        path: 'expenses/:id',
        loadComponent: () => import('./pages/expense-detail').then((m) => m.ExpenseDetailPage),
        title: 'Claim · ClearDesk',
      },
      {
        path: 'calendar',
        loadComponent: () => import('./pages/calendar').then((m) => m.CalendarPage),
        title: 'Team calendar · ClearDesk',
      },
      {
        path: 'approvals',
        canActivate: [roleGuard('Manager', 'Finance', 'Admin')],
        loadComponent: () => import('./pages/approvals').then((m) => m.ApprovalsPage),
        title: 'Approvals · ClearDesk',
      },
      {
        path: 'dashboard',
        canActivate: [roleGuard('Manager', 'Finance', 'Admin')],
        loadComponent: () => import('./pages/dashboard').then((m) => m.DashboardPage),
        title: 'Dashboard · ClearDesk',
      },
      {
        path: 'emails',
        canActivate: [roleGuard('Admin')],
        loadComponent: () => import('./pages/emails').then((m) => m.EmailsPage),
        title: 'Emails sent · ClearDesk',
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
