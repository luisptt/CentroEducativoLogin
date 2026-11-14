
import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  inject,
  Injectable,
  signal
} from '@angular/core';

import {
  Observable,
  catchError,
  finalize,
  map,
  of,
  shareReplay
} from 'rxjs';

import {
  AuthenticationApiService
} from './authentication-api.service';

import {
  AuthSessionService
} from './auth-session.service';

export type SessionRecoveryIssueKind =
  | 'rate-limited'
  | 'temporarily-unavailable';

export interface SessionRecoveryIssue {
  readonly kind: SessionRecoveryIssueKind;
  readonly retryAfterSeconds: number | null;
}

@Injectable({
  providedIn: 'root'
})
export class SessionRecoveryService {

  private readonly authenticationApi =
    inject(AuthenticationApiService);

  private readonly session =
    inject(AuthSessionService);

  private readonly recoveryIssueState =
    signal<SessionRecoveryIssue | null>(null);

  readonly recoveryIssue =
    this.recoveryIssueState.asReadonly();

  private readonly retryNotBeforeState =
    signal<number | null>(null);

  readonly retryNotBeforeEpochMs =
    this.retryNotBeforeState.asReadonly();

  private restorationInProgress:
    Observable<boolean> | null = null;

  // Indica si todavía debemos respetar
  // el plazo informado por el backend.
  isRateLimitActive(): boolean {
    const deadline =
      this.retryNotBeforeState();

    return (
      deadline !== null &&
      Date.now() < deadline
    );
  }

  // Registra errores temporales tanto
  // de refresh como de GET /api/session.
  registerTemporaryFailure(
    error: unknown
  ): void {

    if (
      error instanceof HttpErrorResponse &&
      error.status === 429
    ) {
      const header =
        error.headers.get('Retry-After');

      const parsedSeconds =
        header !== null &&
        /^\d+$/.test(header.trim())
          ? Number(header.trim())
          : 60;

      const seconds =
        Number.isFinite(parsedSeconds)
          ? Math.min(
              3600,
              Math.max(1, parsedSeconds)
            )
          : 60;

      this.retryNotBeforeState.set(
        Date.now() + seconds * 1000
      );

      this.recoveryIssueState.set({
        kind: 'rate-limited',
        retryAfterSeconds: seconds
      });

      return;
    }

    this.retryNotBeforeState.set(null);

    this.recoveryIssueState.set({
      kind: 'temporarily-unavailable',
      retryAfterSeconds: null
    });
  }

  ensureAuthenticated(): Observable<boolean> {

    if (this.session.isAuthenticated()) {

      // No eliminar un límite activo cuando
      // el JWT sigue vigente. La consulta
      // de roles podría continuar limitada.
      if (!this.isRateLimitActive()) {
        this.recoveryIssueState.set(null);
        this.retryNotBeforeState.set(null);
      }

      return of(true);
    }

    if (this.restorationInProgress !== null) {
      return this.restorationInProgress;
    }

    // No intentar refresh durante Retry-After.
    if (this.isRateLimitActive()) {
      return of(false);
    }

    this.retryNotBeforeState.set(null);

    this.restorationInProgress =
      this.authenticationApi
        .refreshSession()
        .pipe(

          map(response => {

            this.session.setAuthentication(
              response
            );

            this.recoveryIssueState.set(null);
            this.retryNotBeforeState.set(null);

            return true;
          }),

          catchError((error: unknown) => {

            if (
              error instanceof HttpErrorResponse &&
              error.status === 401
            ) {
              this.session.clear();

              this.recoveryIssueState.set(null);
              this.retryNotBeforeState.set(null);

              return of(false);
            }

            // 429, 503, 500 o error de red.
            this.registerTemporaryFailure(error);

            return of(false);
          }),

          finalize(() => {
            this.restorationInProgress = null;
          }),

          shareReplay({
            bufferSize: 1,
            refCount: false
          })
        );

    return this.restorationInProgress;
  }
}
