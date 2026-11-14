
import {
  Component,
  computed,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet
} from '@angular/router';

import {
  finalize
} from 'rxjs';

import {
  AuthSessionService
} from '../../../core/auth/auth-session.service';

import {
  SessionLogoutService
} from '../../../core/auth/session-logout.service';

import {
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

import {
  HttpErrorResponse
} from '@angular/common/http';

@Component({
  selector: 'app-application-shell',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet
  ],
  templateUrl: './application-shell.html',
  styleUrl: './application-shell.scss'
})
export class ApplicationShell implements OnInit {

  private readonly sessionApi =
    inject(SessionApiService);

  private readonly authSession =
    inject(AuthSessionService);

  private readonly sessionLogout =
    inject(SessionLogoutService);

  private readonly router =
    inject(Router);

  readonly currentSession =
    signal<CurrentSessionResponse | null>(null);

  readonly loading =
    signal(true);

  readonly isAdministrator =
    computed(
      () =>
        this.currentSession()
          ?.roles.includes('Administrador') === true
    );

  readonly isDirector =
    computed(
      () =>
        this.currentSession()
          ?.roles.includes('Director') === true
    );

  readonly isSecretary =
    computed(
      () =>
        this.currentSession()
          ?.roles.includes('Secretaria') === true
    );

  readonly isTeacher =
    computed(
      () =>
        this.currentSession()
          ?.roles.includes('Maestro') === true
    );

  readonly rolesText =
    computed(
      () =>
        this.currentSession()
          ?.roles.join(', ') ?? ''
    );

  readonly loggingOut =
    this.sessionLogout.loggingOut;

  ngOnInit(): void {
    this.loadSession();
  }

  /**
   * Cerrar sesion desde el menu principal.
   *
   * La revocacion del Refresh Token se
   * realiza mediante SessionLogoutService.
   */
  logout(): void {
    this.sessionLogout.logout();
  }

  /**
   * Recuperar los datos del usuario
   * autenticado y sus roles actuales.
   */
  private loadSession(): void {

    this.loading.set(true);

    this.sessionApi
      .getCurrentSession()
      .pipe(
        finalize(
          () => this.loading.set(false)
        )
      )
      .subscribe({

        next: response => {
          this.currentSession.set(
            response
          );
        },

        
        error: (error: unknown) => {

          // La API confirmó que el JWT no es válido.
          if (
            error instanceof HttpErrorResponse &&
            error.status === 401
          ) {
            this.authSession.clear();

            void this.router.navigateByUrl(
              '/login'
            );

            return;
          }

          // Ante fallos temporales, no afirmar que
          // el usuario cerró sesión ni borrar el JWT.
          // Tampoco mostrar información protegida.
          this.currentSession.set(null);

          void this.router.navigate(
            ['/session-unavailable'],
            {
              queryParams: {
                returnUrl:
                  this.router.url || '/dashboard'
              }
            }
          );
        }
      });
  }
}
