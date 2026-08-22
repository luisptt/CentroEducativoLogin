import {
  inject
} from '@angular/core';

import {
  CanActivateFn,
  Router
} from '@angular/router';

import {
  AuthSessionService
} from './auth-session.service';

export const authenticatedGuard:
  CanActivateFn = () => {
    const session =
      inject(AuthSessionService);

    if (session.isAuthenticated()) {
      return true;
    }

    return inject(Router)
      .createUrlTree(['/login']);
  };