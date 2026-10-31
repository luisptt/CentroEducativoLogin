import {
  inject
} from '@angular/core';

import {
  CanActivateFn,
  Router
} from '@angular/router';

import {
  catchError,
  map,
  of
} from 'rxjs';

import {
  AuthSessionService
} from './auth-session.service';

import {
  SessionApiService
} from '../session/session-api.service';

export const roleGuard: CanActivateFn = route => {
  const authSession =
    inject(AuthSessionService);

  const sessionApi =
    inject(SessionApiService);

  const router =
    inject(Router);

  if (!authSession.isAuthenticated()) {
    return router.createUrlTree([
      '/login'
    ]);
  }

  const allowedRoles =
    route.data?.['roles'] as
      readonly string[] | undefined;

  if (
    allowedRoles === undefined ||
    allowedRoles.length === 0
  ) {
    return router.createUrlTree([
      '/dashboard'
    ]);
  }

  return sessionApi
    .getCurrentSession()
    .pipe(
      map(session => {
        const authorized =
          allowedRoles.some(
            role =>
              session.roles.includes(role)
          );

        if (authorized) {
          return true;
        }

        return router.createUrlTree([
          '/dashboard'
        ]);
      }),

      catchError(() => {
        authSession.clear();

        return of(
          router.createUrlTree([
            '/login'
          ])
        );
      })
    );
};