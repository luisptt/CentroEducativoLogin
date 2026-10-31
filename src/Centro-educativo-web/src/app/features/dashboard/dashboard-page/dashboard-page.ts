import {
  Component,
  computed,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  Router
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
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

interface DashboardOption {
  readonly title: string;
  readonly description: string;
  readonly route: string;
  readonly roles: readonly string[];
  readonly enabled: boolean;
}

@Component({
  selector: 'app-dashboard-page',
  imports: [],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss'
})
export class DashboardPage implements OnInit {
  private readonly sessionApi =
    inject(SessionApiService);

  private readonly authSession =
    inject(AuthSessionService);

  private readonly router =
    inject(Router);

  readonly currentSession =
    signal<CurrentSessionResponse | null>(null);

  readonly loading = signal(true);

  readonly error =
    signal<ApiError | null>(null);

  private readonly options:
    readonly DashboardOption[] = [
      {
        title: 'Gestión de usuarios',
        description:
          'Registrar usuarios y asignar roles del sistema.',
        route: '/administration/users',
        roles: ['Administrador'],
        enabled: true
      },
      {
        title: 'Configuración académica',
        description:
          'Gestionar ciclos, cursos, docentes y horarios.',
        route: '/academic',
        roles: [
          'Administrador'
        ],
        enabled: true
      },
      {
        title: 'Asistencia administrativa',
        description:
          'Gestionar asistencia del personal institucional.',
        route: '/attendance/staff',
        roles: [
          'Administrador'
        ],
        enabled: false
      },
      {
        title: 'Consultas académicas',
        description:
          'Consultar información académica y asistencia.',
        route: '/academic/queries',
        roles: [
          'Administrador',
          'Director'
        ],
        enabled: false
      },
      {
        title: 'Solicitudes pendientes',
        description:
          'Revisar solicitudes de asistencia pendientes.',
        route: '/attendance/requests',
        roles: [
          'Secretaria'
        ],
        enabled: false
      },
      {
        title: 'Correcciones de asistencia',
        description:
          'Aprobar o rechazar correcciones solicitadas.',
        route: '/attendance/corrections',
        roles: [
          'Secretaria'
        ],
        enabled: false
      },
      {
        title: 'Mis clases',
        description:
          'Consultar los cursos y horarios asignados.',
        route: '/academic/my-classes',
        roles: [
          'Maestro'
        ],
        enabled: false
      },
      {
        title: 'Registrar asistencia',
        description:
          'Registrar la asistencia de los grupos del día.',
        route: '/attendance/register',
        roles: [
          'Maestro'
        ],
        enabled: false
      },
      {
        title: 'Solicitar corrección',
        description:
          'Solicitar cambios sobre una asistencia registrada.',
        route: '/attendance/correction-request',
        roles: [
          'Maestro'
        ],
        enabled: false
      },
      {
        title: 'Historial de asistencia',
        description:
          'Consultar el historial permitido según el rol.',
        route: '/attendance/history',
        roles: [
          'Administrador',
          'Director',
          'Secretaria',
          'Maestro'
        ],
        enabled: false
      },
      {
        title: 'Dashboard de asistencia',

        description:
          'Consultar ranking académico y estudiantes ausentes por fecha.',

        route: '/reports/attendance',

        roles: [
          'Administrador',
          'Director',
          'Secretaria'
        ],

        enabled: true
      }
    ];

  readonly visibleOptions = computed(
    () => {
      const roles =
        this.currentSession()?.roles ?? [];

      return this.options.filter(
        option =>
          option.roles.some(
            role => roles.includes(role)
          )
      );
    }
  );

  readonly rolesText = computed(
    () =>
      this.currentSession()
        ?.roles.join(', ') ?? ''
  );

  ngOnInit(): void {
    this.loadSession();
  }

  openOption(option: DashboardOption): void {
    if (!option.enabled) {
      return;
    }

    void this.router.navigateByUrl(
      option.route
    );
  }

  logout(): void {
    this.authSession.clear();

    void this.router.navigateByUrl(
      '/login'
    );
  }

  private loadSession(): void {
    this.loading.set(true);
    this.error.set(null);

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