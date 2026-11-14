
import {
  inject
} from '@angular/core';

import {
  CanActivateFn,
  Router
} from '@angular/router';

import {
  map
} from 'rxjs';

import {
  SessionRecoveryService
} from './session-recovery.service';

export const authenticatedGuard:
  CanActivateFn = (_route, state) => {

    const recovery =
      inject(SessionRecoveryService);

    const router =
      inject(Router);

    return recovery
      .ensureAuthenticated()
      .pipe(

        map(isAuthenticated => {

          if (isAuthenticated) {
            return true;
          }

          // El backend no pudo verificar
          // la sesión por una falla temporal.
          if (recovery.recoveryIssue() !== null) {

            const returnUrl =
              typeof state.url === 'string' &&
              state.url.startsWith('/')
                ? state.url
                : '/dashboard';

            return router.createUrlTree(
              ['/session-unavailable'],
              {
                queryParams: {
                  returnUrl
                }
              }
            );
          }

          // Sesión inválida: regresar al login.
          return router.createUrlTree([
            '/login'
          ]);
        })
      );
  };
