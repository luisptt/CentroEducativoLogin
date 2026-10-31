import {
  Component,
  computed,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  HttpClient,
  HttpErrorResponse
} from '@angular/common/http';

import {
  RouterLink
} from '@angular/router';

import {
  FormsModule
} from '@angular/forms';

import {
  SessionApiService
} from '../../../core/session/session-api.service';

interface UsuarioListado {
  id: string;
  userName: string;
  nombres: string;
  apellidos: string;
  email: string | null;
  emailConfirmed: boolean;
  activo: boolean;
  mfaConfigurado: boolean;
  roles: string[];
}

@Component({
  selector: 'app-user-directory-page',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink
  ],

  template: `
    <section class="directorio">

      <header class="encabezado">
        <div>
          <h1>Usuarios registrados</h1>

          <p>
            Consulta las cuentas del Centro Educativo
            y administra su estado.
          </p>
        </div>

        <a
          class="boton-principal"
          routerLink="/administration/users">

          Crear usuario
        </a>
      </header>

      <<div class="resumen">

        <div class="indicador">
            <span>Total de usuarios</span>

            <strong>
            {{
                listadoDisponible()
                ? usuarios().length
                : '—'
            }}
            </strong>
        </div>

        <div class="indicador">
            <span>Activos</span>

            <strong>
            {{
                listadoDisponible()
                ? totalActivos()
                : '—'
            }}
            </strong>
        </div>

        <div class="indicador">
            <span>Desactivados</span>

            <strong>
            {{
                listadoDisponible()
                ? totalInactivos()
                : '—'
            }}
            </strong>
        </div>

        </div>

      <section class="panel">

        <h2>Listado de usuarios</h2>

        <div class="filtros">

          <label>
            Buscar usuario

            <input
              type="search"
              placeholder="Nombre o usuario"
              [ngModel]="busqueda()"
              (ngModelChange)="busqueda.set($event)"
            />
          </label>

          <label>
            Estado

            <select
              [ngModel]="filtroEstado()"
              (ngModelChange)="filtroEstado.set($event)">

              <option value="todos">Todos</option>
              <option value="activos">Activos</option>
              <option value="inactivos">
                Desactivados
              </option>

            </select>
          </label>

          <button
            type="button"
            class="boton-secundario"
            [disabled]="cargando()"
            (click)="cargarUsuarios()">

            Actualizar
          </button>

        </div>

        @if (error()) {
          <p class="mensaje-error" role="alert">
            {{ error() }}
          </p>
        }

        @if (exito()) {
          <p class="mensaje-exito" role="status">
            {{ exito() }}
          </p>
        }

        @if (cargando()) {

          <p>Cargando usuarios...</p>

        } @else {

          <div class="tabla-contenedor">

            <table>
              <thead>
                <tr>
                  <th>Usuario</th>
                  <th>Nombre completo</th>
                  <th>Rol</th>
                  <th>Correo</th>
                  <th>Confirmación</th>
                  <th>MFA</th>
                  <th>Estado</th>
                  <th>Acción</th>
                </tr>
              </thead>

              <tbody>

                @for (
                  usuario of usuariosFiltrados();
                  track usuario.id
                ) {

                  <tr>
                    <td>{{ usuario.userName }}</td>

                    <td>
                      {{ usuario.nombres }}
                      {{ usuario.apellidos }}
                    </td>

                    <td>
                      {{ usuario.roles.join(', ') || 'Sin rol' }}
                    </td>

                    <td>
                      {{ usuario.email || 'No registrado' }}
                    </td>

                    <td>
                      {{
                        usuario.emailConfirmed
                          ? 'Confirmado'
                          : 'Pendiente'
                      }}
                    </td>

                    <td>
                      {{
                        usuario.mfaConfigurado
                          ? 'Configurado'
                          : 'Pendiente'
                      }}
                    </td>

                    <td>
                      <span
                        class="estado"
                        [class.activo]="usuario.activo">

                        {{
                          usuario.activo
                            ? 'Activo'
                            : 'Desactivado'
                        }}

                      </span>
                    </td>

                    <td>
                      @if (
                        usuario.activo
                        && !esUsuarioActual(usuario)
                      ) {

                        <button
                          type="button"
                          class="boton-peligro"
                          [disabled]="desactivandoId() !== null"
                          (click)="desactivar(usuario)">

                          {{
                            desactivandoId() === usuario.id
                              ? 'Procesando...'
                              : 'Desactivar'
                          }}

                        </button>

                      } @else {

                        <span class="no-disponible">
                          {{
                            esUsuarioActual(usuario)
                              ? 'Cuenta actual'
                              : '—'
                          }}
                        </span>

                      }
                    </td>
                  </tr>

                } @empty {

                <tr>
                    <td colspan="8">
                        {{
                        listadoDisponible()
                            ? 'No se encontraron usuarios.'
                            : 'No fue posible cargar el listado de usuarios.'
                        }}
                    </td>
                </tr>

                }

              </tbody>
            </table>

          </div>
        }
      </section>
    </section>
  `,

  styles: [`
    .directorio {
      max-width: 1500px;
      margin: 0 auto;
      padding: 24px;
      color: #20364b;
    }

    .encabezado {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 20px;
      flex-wrap: wrap;
      margin-bottom: 24px;
    }

    h1 {
      margin: 0 0 8px;
      font-size: 27px;
    }

    h2 {
      font-size: 19px;
      margin-bottom: 20px;
    }

    .encabezado p {
      color: #607387;
      margin: 0;
    }

    .resumen {
      display: grid;
      grid-template-columns:
        repeat(3, minmax(0, 1fr));
      gap: 16px;
      margin-bottom: 24px;
    }

    .indicador,
    .panel {
      background: white;
      border: 1px solid #dce4eb;
      border-radius: 12px;
      padding: 22px;
    }

    .indicador {
      display: flex;
      flex-direction: column;
      gap: 10px;
    }

    .indicador span {
      color: #607387;
      font-size: 14px;
    }

    .indicador strong {
      font-size: 28px;
    }

    .filtros {
      display: flex;
      align-items: end;
      flex-wrap: wrap;
      gap: 12px;
      margin-bottom: 22px;
    }

    label {
      display: flex;
      flex-direction: column;
      gap: 7px;
      font-weight: 600;
      font-size: 14px;
    }

    input,
    select {
      min-width: 190px;
      padding: 10px;
      border: 1px solid #c2ced9;
      border-radius: 7px;
      font: inherit;
    }

    button,
    .boton-principal {
      padding: 11px 15px;
      border-radius: 7px;
      cursor: pointer;
      font: inherit;
      text-decoration: none;
    }

    .boton-principal {
      background: #143a57;
      color: white;
    }

    .boton-secundario {
      border: 1px solid #b5c9d8;
      background: #eaf2f8;
      color: #143a57;
    }

    .boton-peligro {
      border: 1px solid #c96f6f;
      background: #fff1f1;
      color: #9b2525;
    }

    button:disabled {
      opacity: 0.5;
      cursor: not-allowed;
    }

    .tabla-contenedor {
      overflow-x: auto;
    }

    table {
      width: 100%;
      border-collapse: collapse;
      font-size: 14px;
    }

    th,
    td {
      padding: 12px;
      text-align: left;
      border-bottom: 1px solid #e3eaf0;
      white-space: nowrap;
    }

    th {
      background: #eaf0f5;
      color: #143a57;
    }

    .estado {
      padding: 5px 9px;
      border-radius: 6px;
      background: #f7dfdf;
      color: #972b2b;
    }

    .estado.activo {
      background: #ddf4e7;
      color: #167044;
    }

    .no-disponible {
      color: #748395;
    }

    .mensaje-error,
    .mensaje-exito {
      padding: 12px;
      border-radius: 7px;
      margin-bottom: 15px;
    }

    .mensaje-error {
      background: #fff0f0;
      color: #9b2525;
    }

    .mensaje-exito {
      background: #e4f6eb;
      color: #166b3f;
    }

    @media (max-width: 750px) {
      .directorio {
        padding: 12px;
      }

      .resumen {
        grid-template-columns: 1fr;
      }

      .filtros label {
        width: 100%;
      }
    }
  `]
})
export class UserDirectoryPage implements OnInit {

  private readonly http = inject(HttpClient);

  private readonly sessionApi =
    inject(SessionApiService);

  readonly usuarios = signal<UsuarioListado[]>([]);

  readonly usuarioActual = signal('');

  readonly cargando = signal(false);

  readonly desactivandoId = signal<string | null>(null);

  readonly error = signal('');

  readonly exito = signal('');

  readonly busqueda = signal('');

  readonly filtroEstado = signal('todos');

  readonly listadoDisponible = signal(false);

  readonly totalActivos = computed(
    () => this.usuarios().filter(x => x.activo).length
  );

  readonly totalInactivos = computed(
    () => this.usuarios().filter(x => !x.activo).length
  );

  readonly usuariosFiltrados = computed(() => {

    const texto = this.busqueda()
      .trim()
      .toLowerCase();

    const estado = this.filtroEstado();

    return this.usuarios().filter(usuario => {

      const coincideTexto =
        !texto
        || usuario.userName.toLowerCase().includes(texto)
        || (
          `${usuario.nombres} ${usuario.apellidos}`
        ).toLowerCase().includes(texto);

      const coincideEstado =
        estado === 'todos'
        || (
          estado === 'activos'
          && usuario.activo
        )
        || (
          estado === 'inactivos'
          && !usuario.activo
        );

      return coincideTexto && coincideEstado;
    });
  });

  ngOnInit(): void {

    this.sessionApi.getCurrentSession()
      .subscribe({

        next: sesion => {
          this.usuarioActual.set(sesion.userName);
          this.cargarUsuarios();
        },

        error: () => {
          this.error.set(
            'No fue posible validar la sesión.'
          );
        }
      });
  }

  cargarUsuarios(): void {

    this.cargando.set(true);
    this.error.set('');
    this.listadoDisponible.set(false);

    this.http.get<UsuarioListado[]>('/api/users')
      .subscribe({

        next: resultado => {
          this.usuarios.set(resultado);
          this.listadoDisponible.set(true);
          this.cargando.set(false);
        },

        error: (err: HttpErrorResponse) => {
          this.cargando.set(false);
          this.mostrarError(err);
        }
      });
  }

  esUsuarioActual(usuario: UsuarioListado): boolean {

    return usuario.userName.toLowerCase()
      === this.usuarioActual().toLowerCase();
  }

  desactivar(usuario: UsuarioListado): void {

    if (
      !usuario.activo
      || this.desactivandoId() !== null
      || this.esUsuarioActual(usuario)
    ) {
      return;
    }

    const confirmado = window.confirm(
      `¿Deseas desactivar a ${usuario.userName}?\n\n` +
      'No se eliminarán sus registros históricos. ' +
      'Se revocarán sus sesiones según las reglas del backend.'
    );

    if (!confirmado) {
      return;
    }

    this.error.set('');
    this.exito.set('');
    this.desactivandoId.set(usuario.id);

    this.http.delete(
      `/api/users/${encodeURIComponent(usuario.id)}`
    ).subscribe({

      next: () => {

        this.desactivandoId.set(null);

        this.exito.set(
          `Usuario ${usuario.userName} desactivado correctamente.`
        );

        this.cargarUsuarios();
      },

      error: (err: HttpErrorResponse) => {

        this.desactivandoId.set(null);
        this.mostrarError(err);
      }
    });
  }

  private mostrarError(err: HttpErrorResponse): void {

    if (err.status === 401) {
      this.error.set(
        'La sesión expiró o no está autorizada.'
      );
      return;
    }

    if (err.status === 403) {
      this.error.set(
        'No tienes permisos para esta operación.'
      );
      return;
    }

    if (err.status === 404) {
      this.error.set(
        'No se encontró el usuario o el endpoint.'
      );
      return;
    }

    this.error.set(
      'No se pudo completar la operación. ' +
      'Consulta los logs del servidor.'
    );
  }
}