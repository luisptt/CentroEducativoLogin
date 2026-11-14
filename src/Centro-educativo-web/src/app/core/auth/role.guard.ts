
import {
  HttpErrorResponse
} from '@angular/common/http';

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
  of,
  switchMap
} from 'rxjs';

import {
  AuthSessionService
} from './auth-session.service';

import {
  SessionRecoveryService
} from './session-recovery.service';

import {
  SessionApiService
} from '../session/session-api.service';

export const roleGuard: CanActivateFn = (
  route,
  state
) => {

  const authSession =
    inject(AuthSessionService);

  const recovery =
    inject(SessionRecoveryService);

  const sessionApi =
    inject(SessionApiService);

  const router =
    inject(Router);

  const allowedRoles =
    route.data?.['roles'] as
      readonly string[] | undefined;

  const returnUrl =
    typeof state.url === 'string' &&
    state.url.startsWith('/')
      ? state.url
      : '/dashboard';

  const loginRedirect = () =>
    router.createUrlTree(['/login']);

  const dashboardRedirect = () =>
    router.createUrlTree(['/dashboard']);

  const unavailableRedirect = () =>
    router.createUrlTree(
      ['/session-unavailable'],
      {
        queryParams: {
          returnUrl
        }
      }
    );

  return recovery
    .ensureAuthenticated()
    .pipe(

      switchMap(isAuthenticated => {

        if (!isAuthenticated) {

          if (
            recovery.recoveryIssue() !== null
          ) {
            return of(
              unavailableRedirect()
            );
          }

          return of(
            loginRedirect()
          );
        }

        // Evitar una nueva consulta de roles
        // mientras siga activo Retry-After.
        if (recovery.isRateLimitActive()) {
          return of(
            unavailableRedirect()
          );
        }

        // Denegar acceso si la ruta no
        // tiene roles permitidos definidos.
        if (
          !Array.isArray(allowedRoles) ||
          allowedRoles.length === 0
        ) {
          return of(
            dashboardRedirect()
          );
        }

        return sessionApi
          .getCurrentSession()
          .pipe(

            map(currentSession => {

              const hasPermission =
                allowedRoles.some(role =>
                  currentSession.roles.includes(
                    role
                  )
                );

              return hasPermission
                ? true
                : dashboardRedirect();
            }),

            catchError((error: unknown) => {

              if (
                error instanceof HttpErrorResponse
              ) {

                if (error.status === 401) {

                  authSession.clear();

                  return of(
                    loginRedirect()
                  );
                }

                if (
                  error.status === 429 ||
                  error.status === 0 ||
                  error.status >= 500
                ) {

                  // Registrar Retry-After también
                  // cuando falla GET /api/session.
                  recovery.registerTemporaryFailure(
                    error
                  );

                  return of(
                    unavailableRedirect()
                  );
                }
              }

              // 403 y otros errores:
              // acceso denegado.
              return of(
                dashboardRedirect()
              );
            })
          );
      })
    );
};
