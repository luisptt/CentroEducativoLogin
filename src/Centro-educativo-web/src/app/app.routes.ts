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
  {
    path: 'login',

    loadComponent: () =>
      import(
        './features/authentication/login-page/login-page'
      ).then(
        module => module.LoginPage
      )
  },

  // Se conserva fuera del nuevo layout
  // porque pertenece al trabajo previo de operaciones.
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

      {
        path: 'academic',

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
            './features/academic/academic-configuration-page/academic-configuration-page'
          ).then(
            module =>
              module.AcademicConfigurationPage
          )
      },

      {
        path: '',
        pathMatch: 'full',
        redirectTo: 'dashboard'
      }
    ]
  },

  {
    path: '**',
    redirectTo: 'dashboard'
  }
];