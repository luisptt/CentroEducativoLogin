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
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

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

  ngOnInit(): void {
    this.loadSession();
  }

  logout(): void {
    this.authSession.clear();

    void this.router.navigateByUrl(
      '/login'
    );
  }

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

        error: () => {
          this.authSession.clear();

          void this.router.navigateByUrl(
            '/login'
          );
        }
      });
  }
}