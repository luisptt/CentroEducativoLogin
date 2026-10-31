import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { SessionApiService } from '../../../core/session/session-api.service';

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

interface ActualizarCorreoResponse {
  usuarioId: string;
  email: string;
  emailConfirmed: boolean;
  actualizado: boolean;
}

@Component({
  selector: 'app-user-directory-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './user-directory-page.html',
  styleUrl: './user-directory-page.scss'
})
export class UserDirectoryPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly sessionApi = inject(SessionApiService);

  readonly usuarios = signal<UsuarioListado[]>([]);
  readonly usuarioActual = signal('');
  readonly cargando = signal(false);
  readonly desactivandoId = signal<string | null>(null);
  readonly usuarioEditando = signal<UsuarioListado | null>(null);
  readonly correoEditado = signal('');
  readonly guardandoCorreo = signal(false);
  readonly errorCorreo = signal('');
  readonly error = signal('');
  readonly exito = signal('');
  readonly busqueda = signal('');
  readonly filtroEstado = signal('todos');
  readonly listadoDisponible = signal(false);

  readonly totalActivos = computed(
    () => this.usuarios().filter(usuario => usuario.activo).length
  );

  readonly totalInactivos = computed(
    () => this.usuarios().filter(usuario => !usuario.activo).length
  );

  readonly usuariosFiltrados = computed(() => {
    const texto = this.busqueda().trim().toLowerCase();
    const estado = this.filtroEstado();

    return this.usuarios().filter(usuario => {
      const coincideTexto =
        !texto
        || usuario.userName.toLowerCase().includes(texto)
        || `${usuario.nombres} ${usuario.apellidos}`
          .toLowerCase().includes(texto);

      const coincideEstado =
        estado === 'todos'
        || (estado === 'activos' && usuario.activo)
        || (estado === 'inactivos' && !usuario.activo);

      return coincideTexto && coincideEstado;
    });
  });

  ngOnInit(): void {
    this.sessionApi.getCurrentSession().subscribe({
      next: sesion => {
        this.usuarioActual.set(sesion.userName);
        this.cargarUsuarios();
      },
      error: () => {
        this.error.set('No fue posible validar la sesión.');
      }
    });
  }

  cargarUsuarios(): void {
    if (this.guardandoCorreo()) {
      return;
    }

    this.cargando.set(true);
    this.error.set('');
    this.listadoDisponible.set(false);

    this.http.get<UsuarioListado[]>('/api/users').subscribe({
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

  abrirEdicionCorreo(usuario: UsuarioListado): void {
    if (
      !usuario.activo
      || this.guardandoCorreo()
      || this.desactivandoId() !== null
    ) {
      return;
    }

    this.usuarioEditando.set(usuario);
    this.correoEditado.set(usuario.email ?? '');
    this.errorCorreo.set('');
    this.error.set('');
    this.exito.set('');
  }

  cancelarEdicionCorreo(): void {
    if (this.guardandoCorreo()) {
      return;
    }

    this.usuarioEditando.set(null);
    this.correoEditado.set('');
    this.errorCorreo.set('');
  }

  guardarCorreo(): void {
    const usuario = this.usuarioEditando();
    if (
      !usuario
      || !usuario.activo
      || this.guardandoCorreo()
      || this.desactivandoId() !== null
    ) {
      return;
    }

    const email = this.correoEditado().trim();
    const formatoCorreo =
      /^[A-Za-z0-9](?:[A-Za-z0-9._%+-]*[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$/;

    if (!email || email.length > 254 || !formatoCorreo.test(email)) {
      this.errorCorreo.set('Ingrese un correo electrónico válido.');
      return;
    }

    this.guardandoCorreo.set(true);
    this.errorCorreo.set('');
    this.error.set('');
    this.exito.set('');

    this.http.put<ActualizarCorreoResponse>(
      `/api/users/${encodeURIComponent(usuario.id)}/email`,
      { email }
    ).subscribe({
      next: respuesta => {
        this.guardandoCorreo.set(false);
        this.usuarios.update(lista => lista.map(item =>
          item.id === usuario.id
            ? {
                ...item,
                email: respuesta.email,
                emailConfirmed: respuesta.emailConfirmed
              }
            : item
        ));

        this.usuarioEditando.set(null);
        this.correoEditado.set('');
        this.exito.set(
          respuesta.actualizado
            ? `Correo de ${usuario.userName} actualizado. Pendiente de confirmación.`
            : `El correo de ${usuario.userName} ya estaba registrado.`
        );
        this.cargarUsuarios();
      },
      error: (err: HttpErrorResponse) => {
        this.guardandoCorreo.set(false);
        const codigo = err.error?.code;

        if (err.status === 409 && codigo === 'Email.AlreadyExists') {
          this.errorCorreo.set('El correo ya pertenece a otro usuario.');
        } else if (err.status === 409 && codigo === 'User.Inactive') {
          this.errorCorreo.set('No se puede modificar una cuenta desactivada.');
        } else if (err.status === 409 && codigo === 'Email.ConcurrentChange') {
          this.errorCorreo.set('La información fue modificada. Actualiza el listado e inténtalo nuevamente.');
        } else if (err.status === 400) {
          this.errorCorreo.set('El correo no cumple las validaciones.');
        } else if (err.status === 401 || err.status === 403) {
          this.errorCorreo.set('La sesión no tiene autorización para editar correos.');
        } else if (err.status === 404) {
          this.errorCorreo.set('No se encontró el usuario o el servicio de actualización.');
        } else {
          this.errorCorreo.set('No fue posible guardar el correo. Verifica la conexión con el servidor.');
        }
      }
    });
  }

  desactivar(usuario: UsuarioListado): void {
    if (
      !usuario.activo
      || this.desactivandoId() !== null
      || this.guardandoCorreo()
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
      this.error.set('La sesión expiró o no está autorizada.');
    } else if (err.status === 403) {
      this.error.set('No tienes permisos para esta operación.');
    } else if (err.status === 404) {
      this.error.set('No se encontró el usuario o el endpoint.');
    } else {
      this.error.set(
        'No se pudo completar la operación. Consulta los logs del servidor.'
      );
    }
  }
}
