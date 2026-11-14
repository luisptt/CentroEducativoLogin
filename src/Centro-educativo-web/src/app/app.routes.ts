
import {
  Routes
} from '@angular/router';

import {
  authenticatedGuard
} from './core/auth/authenticated.guard';

import {
  roleGuard
} from './core/auth/role.guard';

export const routes: Routes = [

  // ==========================================
  // RUTAS PUBLICAS
  // ==========================================

  {
    path: 'olvide-mi-contrasena',
    data: { modo: 'solicitud' },
    loadComponent: () => import('./features/authentication/recuperacion-page/recuperacion-page')
      .then(m => m.RecuperacionPage)
  },
  {
    path: 'restablecer-contrasena',
    data: { modo: 'cambio' },
    loadComponent: () => import('./features/authentication/recuperacion-page/recuperacion-page')
      .then(m => m.RecuperacionPage)
  },
  {
    path: 'confirmar-correo',
    data: { modo: 'confirmar' },
    loadComponent: () => import('./features/authentication/recuperacion-page/recuperacion-page')
      .then(m => m.RecuperacionPage)
  },
  {
    path: 'login',

    loadComponent: () =>
      import(
        './features/authentication/login-page/login-page'
      ).then(
        module => module.LoginPage
      )
  },

  // Esta ruta debe estar ANTES
  // de las rutas protegidas y del comodin **.
  {
    path: 'session-unavailable',

    loadComponent: () =>
      import(
        './features/authentication/session-unavailable-page/session-unavailable-page'
      ).then(
        module => module.SessionUnavailablePage
      )
  },

  // ==========================================
  // OPERACIONES
  // ==========================================

  {
    path: 'operations',

    canActivate: [
      authenticatedGuard
    ],

    loadComponent: () =>
      import(
        './features/operations/operations-dashboard/operations-dashboard'
      ).then(
        module =>
          module.OperationsDashboard
      )
  },

  // ==========================================
  // LAYOUT PRINCIPAL PROTEGIDO
  // ==========================================

  {
    path: '',

    canActivate: [
      authenticatedGuard
    ],

    loadComponent: () =>
      import(
        './shared/layout/application-shell/application-shell'
      ).then(
        module =>
          module.ApplicationShell
      ),

    children: [

      // DASHBOARD
      {
        path: 'academic/students-by-grade',
        canActivate: [roleGuard],
        data: { roles: ['Secretaria', 'Director', 'Administrador'] },
        loadComponent: () => import('./features/academic/alumnos-por-grado-page/alumnos-por-grado-page')
          .then(module => module.AlumnosPorGradoPage)
      },
      {
        path: 'academic/queries',
        canActivate: [roleGuard],
        data: { roles: ['Director'] },
        loadComponent: () => import('./features/academic/consultas-academicas-page/consultas-academicas-page')
          .then(module => module.ConsultasAcademicasPage)
      },
      {
        path: 'dashboard',

        loadComponent: () =>
          import(
            './features/dashboard/dashboard-page/dashboard-page'
          ).then(
            module =>
              module.DashboardPage
          )
      },

      // REGISTRO DE USUARIOS
      {
        path: 'administration/users',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador'
          ]
        },

        loadComponent: () =>
          import(
            './features/administration/user-registration-page/user-registration-page'
          ).then(
            module =>
              module.UserRegistrationPage
          )
      },

      // LISTADO DE USUARIOS
      {
        path: 'administration/mfa-recovery',
        canActivate: [roleGuard],
        data: { roles: ['Administrador'], modo: 'mfa' },
        loadComponent: () => import('./features/authentication/recuperacion-page/recuperacion-page')
          .then(m => m.RecuperacionPage)
      },
      {
        path: 'account/confirmar-correo',
        data: { modo: 'correo' },
        loadComponent: () => import('./features/authentication/recuperacion-page/recuperacion-page')
          .then(m => m.RecuperacionPage)
      },
      {
        path: 'administration/users/list',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador'
          ]
        },

        loadComponent: () =>
          import(
            './features/administration/user-directory-page/user-directory-page'
          ).then(
            module => module.UserDirectoryPage
          )
      },

      // AUDITORIA DE USUARIOS
      {
        path: 'reports/deactivated-users',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador'
          ]
        },

        loadComponent: () =>
          import(
            './features/reports/deactivated-users-report-page/deactivated-users-report-page'
          ).then(
            module =>
              module.DeactivatedUsersReportPage
          )
      },

      {
        path: 'attendance/staff',
        canActivate: [roleGuard],
        data: { roles: ['Administrador', 'Director', 'Secretaria', 'Maestro'] },
        loadComponent: () =>
          import('./features/attendance/attendance-staff-page/attendance-staff-page')
            .then(module => module.AttendanceStaffPage)
      },

      {
        path: 'planificaciones',
        canActivate: [roleGuard],
        data: { roles: ['Maestro', 'Director'] },
        loadComponent: () =>
          import('./features/planificaciones/planificaciones-page/planificaciones-page')
            .then(module => module.PlanificacionesPage)
      },

      {
        path: 'academic/my-classes',
        canActivate: [roleGuard],
        data: { roles: ['Maestro'] },
        loadComponent: () =>
          import('./features/academic/mis-clases-page/mis-clases-page')
            .then(module => module.MisClasesPage)
      },

      {
        path: 'attendance/direct-correction',
        canActivate: [roleGuard],
        data: { roles: ['Secretaria'] },
        loadComponent: () =>
          import('./features/attendance/attendance-direct-correction-page/attendance-direct-correction-page')
            .then(module => module.AttendanceDirectCorrectionPage)
      },

      {
        path: 'academic/students',
        canActivate: [roleGuard],
        data: { roles: ['Secretaria'] },
        loadComponent: () =>
          import('./features/academic/estudiantes-page/estudiantes-page')
            .then(module => module.EstudiantesPage)
      },

      // SOLICITUDES PENDIENTES DE SECRETARIA
      {
        path: 'attendance/requests',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Secretaria'
          ]
        },

        loadComponent: () =>
          import(
            './features/attendance/attendance-requests-page/attendance-requests-page'
          ).then(
            module => module.AttendanceRequestsPage
          )
      },

      // REGISTRO DE ASISTENCIA DEL MAESTRO
      {
        path: 'attendance/register',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Maestro'
          ]
        },

        loadComponent: () =>
          import(
            './features/attendance/attendance-register-page/attendance-register-page'
          ).then(
            module =>
              module.AttendanceRegisterPage
          )
      },

      // HISTORIAL DE CORRECCIONES
      {
        path: 'attendance/history',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador',
            'Director',
            'Secretaria',
            'Maestro'
          ]
        },

        loadComponent: () =>
          import(
            './features/attendance/attendance-correction-history-page/attendance-correction-history-page'
          ).then(
            module => module.AttendanceCorrectionHistoryPage
          )
      },
      // SOLICITUD DE CORRECCION DEL MAESTRO
      {
        path: 'attendance/correction-request',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Maestro'
          ]
        },

        loadComponent: () =>
          import(
            './features/attendance/attendance-correction-request-page/attendance-correction-request-page'
          ).then(
            module => module.AttendanceCorrectionRequestPage
          )
      },
      // CORRECCIONES DE ASISTENCIA - SECRETARIA
      {
        path: 'attendance/corrections',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Secretaria'
          ]
        },

        loadComponent: () =>
          import(
            './features/attendance/attendance-corrections-page/attendance-corrections-page'
          ).then(
            module => module.AttendanceCorrectionsPage
          )
      },
      // DASHBOARD DE ASISTENCIA
      {
        path: 'reports/attendance',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador',
            'Director',
            'Secretaria'
          ]
        },

        loadComponent: () =>
          import(
            './features/reports/attendance-dashboard-page'
          ).then(
            module =>
              module.AttendanceDashboardPage
          )
      },

      // CONFIGURACION ACADEMICA
      {
        path: 'academic',

        canActivate: [
          roleGuard
        ],

        data: {
          roles: [
            'Administrador',
            'Director'
          ]
        },

        loadComponent: () =>
          import(
            './features/academic/academic-configuration-page/academic-configuration-page'
          ).then(
            module =>
              module.AcademicConfigurationPage
          )
      },

      // RUTA PRINCIPAL
      {
        path: '',
        pathMatch: 'full',
        redirectTo: 'dashboard'
      }
    ]
  },

  // ==========================================
  // RUTA COMODIN: SIEMPRE AL FINAL
  // ==========================================

  {
    path: '**',
    redirectTo: 'dashboard'
  }
];


