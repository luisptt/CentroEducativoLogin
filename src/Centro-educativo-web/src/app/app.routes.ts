import {
  Routes
} from '@angular/router';

import {
  authenticatedGuard
} from './core/auth/authenticated.guard';

export const routes: Routes = [
  {
    path: 'login',

    loadComponent: () =>
      import(
        './features/authentication/login-page/login-page'
      ).then(module => module.LoginPage)
  },

  {
    path: 'administration/users',

    canActivate: [
      authenticatedGuard
    ],

    loadComponent: () =>
      import(
        './features/administration/user-registration-page/user-registration-page'
      ).then(
        module =>
          module.UserRegistrationPage
      )
  },

  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'login'
  },

  {
    path: '**',
    redirectTo: 'login'
  }
];