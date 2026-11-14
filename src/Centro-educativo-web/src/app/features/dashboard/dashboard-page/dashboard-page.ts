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

import {
  SessionLogoutService
} from '../../../core/auth/session-logout.service';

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

  private readonly sessionLogout =
  inject(SessionLogoutService);

  readonly loading = signal(true);

  readonly error =
    signal<ApiError | null>(null);

  private readonly options:
    readonly DashboardOption[] = [
      {
        title: 'Planificaciones',
        description: 'Cargar y revisar planificaciones por bimestre.',
        route: '/planificaciones',
        roles: ['Maestro', 'Director'],
        enabled: true
      },
      {
        title: 'Corrección directa de asistencia',
        description: 'Consultar y corregir un registro oficial de asistencia estudiantil.',
        route: '/attendance/direct-correction',
        roles: ['Secretaria'],
        enabled: true
      },
      {
        title: 'Alumnos por grado',
        description: 'Consultar matrículas y encargados por ciclo, grado y sección.',
        route: '/academic/students-by-grade',
        roles: ['Secretaria', 'Director', 'Administrador'],
        enabled: true
      },
      {
        title: 'Estudiantes y matrículas',
        description: 'Consultar estudiantes, matricularlos y vincular encargados.',
        route: '/academic/students',
        roles: ['Secretaria'],
        enabled: true
      },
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
        title: 'Asistencia del personal',
        description:
          'Marcar entradas y gestionar registros de asistencia según el rol.',
        route: '/attendance/staff',
        roles: ['Administrador', 'Director', 'Secretaria', 'Maestro'],
        enabled: true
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
        enabled: true
      },
      {
        title: 'Correcciones de asistencia',
        description:
          'Aprobar o rechazar correcciones solicitadas.',
        route: '/attendance/corrections',
        roles: [
          'Secretaria'
        ],
        enabled: true
      },
      {
        title: 'Mis clases',
        description:
          'Consultar los cursos y horarios asignados.',
        route: '/academic/my-classes',
        roles: [
          'Maestro'
        ],
        enabled: true
      },
      {
        title: 'Registrar asistencia',
        description:
          'Registrar la asistencia de los grupos del día.',
        route: '/attendance/register',
        roles: [
          'Maestro'
        ],
        enabled: true
      },
      {
        title: 'Solicitar corrección',
        description:
          'Solicitar cambios sobre una asistencia registrada.',
        route: '/attendance/correction-request',
        roles: [
          'Maestro'
        ],
        enabled: true
      },
      {
        title: 'Historial de correcciones',
        description:
          'Consultar solicitudes de corrección y sus resoluciones.',
        route: '/attendance/history',
        roles: [
          'Administrador',
          'Director',
          'Secretaria',
          'Maestro'
        ],
        enabled: true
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
  this.sessionLogout.logout();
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