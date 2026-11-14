import {
  Component,
  computed,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  Router,
  RouterLink
} from '@angular/router';

import {
  finalize
} from 'rxjs';

import {
  AuthSessionService
} from '../../../core/auth/auth-session.service';

import {
  ApiError,
  mapApiError
} from '../../../core/http/api-error';

import {
  SeedDataApiService
} from '../../../core/operations/seed-data-api.service';

import {
  SeedDataResponse
} from '../../../core/operations/seed-data.models';

import {
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

import {
  SessionLogoutService
} from '../../../core/auth/session-logout.service';

@Component({
  selector: 'app-operations-dashboard',
  imports: [RouterLink],
  templateUrl: './operations-dashboard.html',
  styleUrl: './operations-dashboard.scss'
})
export class OperationsDashboard implements OnInit {
  private readonly sessionApi =
    inject(SessionApiService);

  private readonly seedDataApi =
    inject(SeedDataApiService);

  private readonly authSession =
    inject(AuthSessionService);

  private readonly router =
    inject(Router);
  
  private readonly sessionLogout =
    inject(SessionLogoutService);

  readonly currentSession =
    signal<CurrentSessionResponse | null>(
      null
    );

  readonly sessionLoading = signal(true);
  readonly running = signal(false);

  readonly error =
    signal<ApiError | null>(null);

  readonly result =
    signal<SeedDataResponse | null>(
      null
    );

  readonly isAdministrator = computed(
    () =>
      this.currentSession()
        ?.roles.includes(
          'Administrador'
        ) === true
  );

  readonly rolesText = computed(
    () =>
      this.currentSession()
        ?.roles.join(', ') ?? ''
  );

  readonly rowsByYearTotal = computed(
    () =>
      this.result()
        ?.rowsByYear.reduce(
          (total, item) =>
            total + item.rows,
          0
        ) ?? 0
  );

  ngOnInit(): void {
    this.loadSession();
  }

  executeStressTest(): void {
    if (
      this.running() ||
      !this.isAdministrator() ||
      this.result() !== null
    ) {
      return;
    }

    this.error.set(null);
    this.running.set(true);

    this.seedDataApi
      .executeCommit()
      .pipe(
        finalize(() =>
          this.running.set(false)
        )
      )
      .subscribe({
        next: response => {
          this.result.set(response);
        },

        error: requestError => {
          const mappedError =
            mapApiError(requestError);

          this.error.set(mappedError);

          if (mappedError.status === 401) {
            this.authSession.clear();

            void this.router.navigateByUrl(
              '/login'
            );
          }
        }
      });
  }

  logout(): void {
    this.sessionLogout.logout();
  }

  formatNumber(value: number): string {
    return new Intl.NumberFormat(
      'es-GT'
    ).format(value);
  }

  formatMilliseconds(
    value: number
  ): string {
    return `${this.formatNumber(value)} ms`;
  }

  private loadSession(): void {
    this.sessionLoading.set(true);
    this.error.set(null);

    this.sessionApi
      .getCurrentSession()
      .pipe(
        finalize(() =>
          this.sessionLoading.set(false)
        )
      )
      .subscribe({
        next: response => {
          this.currentSession.set(
            response
          );
        },

        error: requestError => {
          const mappedError =
            mapApiError(requestError);

          this.error.set(mappedError);

          if (mappedError.status === 401) {
            this.authSession.clear();

            void this.router.navigateByUrl(
              '/login'
            );
          }
        }
      });
  }
}
