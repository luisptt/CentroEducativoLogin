import {
  Component,
  DestroyRef,
  ElementRef,
  OnInit,
  ViewChild,
  inject,
  signal
} from '@angular/core';

import {
  FormsModule
} from '@angular/forms';

import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  takeUntilDestroyed
} from '@angular/core/rxjs-interop';

import {
  finalize,
  Observable
} from 'rxjs';

import {
  AttendanceCorrectionsApiService
} from '../Shared/attendance-corrections-api.service';

import {
  SecretaryAttendanceCorrection
} from '../Shared/attendance-corrections.models';

type AccionCorreccion = 'APROBAR' | 'RECHAZAR';

interface ResultadoResolucion {
  solicitudId: number;
  estadoSolicitud: string;
  correlationId: string;
}

@Component({
  selector: 'app-attendance-corrections-page',
  standalone: true,
  imports: [
    FormsModule
  ],
  templateUrl: './attendance-corrections-page.html',
  styleUrl: './attendance-corrections-page.scss'
})
export class AttendanceCorrectionsPage implements OnInit {

  private readonly api =
    inject(AttendanceCorrectionsApiService);

  private readonly destroyRef =
    inject(DestroyRef);

  readonly solicitudes =
    signal<SecretaryAttendanceCorrection[]>([]);

  readonly detalle =
    signal<SecretaryAttendanceCorrection | null>(null);

  readonly cargandoLista = signal(false);
  readonly cargandoDetalle = signal(false);
  readonly procesando = signal(false);

  readonly errorLista = signal<string | null>(null);
  readonly errorDetalle = signal<string | null>(null);
  readonly errorAccion = signal<string | null>(null);

  readonly resultado =
    signal<ResultadoResolucion | null>(null);

  readonly accionConfirmacion =
    signal<AccionCorreccion | null>(null);

  @ViewChild('dialogoConfirmacion')
  private dialogoConfirmacion?: ElementRef<HTMLDialogElement>;

  comentarioResolucion = '';

  ngOnInit(): void {
    this.cargarPendientes();
  }

  cargarPendientes(): void {

    if (this.cargandoLista() || this.procesando()) {
      return;
    }

    this.errorLista.set(null);
    this.cargandoLista.set(true);

    this.api.getPendingCorrections()
      .pipe(
        finalize(() => {
          this.cargandoLista.set(false);
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {
          this.solicitudes.set(respuesta);
        },

        error: error => {
          this.solicitudes.set([]);
          this.errorLista.set(this.leerError(error));
        }
      });
  }

  verDetalle(
    solicitud: SecretaryAttendanceCorrection
  ): void {

    if (this.cargandoDetalle() || this.procesando()) {
      return;
    }

    this.detalle.set(null);
    this.errorDetalle.set(null);
    this.errorAccion.set(null);
    this.resultado.set(null);

    this.comentarioResolucion = '';
    this.cargandoDetalle.set(true);

    this.api.getCorrectionDetail(solicitud.solicitudId)
      .pipe(
        finalize(() => {
          this.cargandoDetalle.set(false);
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {
          this.detalle.set(respuesta);
        },

        error: error => {
          this.errorDetalle.set(this.leerError(error));
        }
      });
  }

  cerrarDetalle(): void {

    if (this.procesando()) {
      return;
    }

    this.detalle.set(null);
    this.comentarioResolucion = '';

    this.errorDetalle.set(null);
    this.errorAccion.set(null);
  }

  resolver(accion: AccionCorreccion, confirmado = false): void {

    if (this.procesando()) {
      return;
    }

    this.errorAccion.set(null);

    const solicitud = this.detalle();

    if (!solicitud) {
      this.errorAccion.set(
        'Selecciona una solicitud pendiente.'
      );
      return;
    }

    if (solicitud.estadoSolicitud !== 'PENDIENTE') {
      this.errorAccion.set(
        'La solicitud ya no se encuentra pendiente.'
      );
      return;
    }

    const comentario = this.comentarioResolucion.trim();

    if (comentario.length < 10 || comentario.length > 500) {
      this.errorAccion.set(
        'El comentario debe contener entre 10 y 500 caracteres.'
      );
      return;
    }

    if (!confirmado) {

      const dialogo =
        this.dialogoConfirmacion?.nativeElement;

      if (!dialogo || dialogo.open) {
        this.errorAccion.set(
          'No fue posible abrir la confirmación.'
        );
        return;
      }

      this.accionConfirmacion.set(accion);
      dialogo.showModal();
      return;
    }

    if (this.accionConfirmacion() !== accion) {
      return;
    }

    this.cerrarModalConfirmacion();

    this.procesando.set(true);
    this.resultado.set(null);

    let completada = false;

    const peticion: Observable<{
      request: {
        solicitudCorreccionAsistenciaEstudianteId: number;
        estadoSolicitud: string;
        correlationId: string;
      };
    }> = accion === 'APROBAR'
      ? this.api.approveCorrection(
          solicitud.solicitudId,
          comentario
        )
      : this.api.rejectCorrection(
          solicitud.solicitudId,
          comentario
        );

    peticion
      .pipe(
        finalize(() => {
          this.procesando.set(false);

          if (completada) {
            this.cargarPendientes();
          }
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {

          completada = true;

          this.resultado.set({
            solicitudId:
              respuesta.request.solicitudCorreccionAsistenciaEstudianteId,

            estadoSolicitud:
              respuesta.request.estadoSolicitud,

            correlationId:
              respuesta.request.correlationId
          });

          this.detalle.set(null);
          this.comentarioResolucion = '';

          this.solicitudes.update(actuales =>
            actuales.filter(
              item => item.solicitudId !== solicitud.solicitudId
            )
          );
        },

        error: error => {
          this.errorAccion.set(this.leerError(error));
        }
      });
  }

  confirmarResolucion(): void {

    const accion = this.accionConfirmacion();

    if (!accion || this.procesando()) {
      return;
    }

    this.resolver(accion, true);
  }

  cancelarConfirmacion(): void {

    if (this.procesando()) {
      return;
    }

    this.cerrarModalConfirmacion();
  }

  private cerrarModalConfirmacion(): void {

    const dialogo =
      this.dialogoConfirmacion?.nativeElement;

    if (dialogo?.open) {
      dialogo.close();
    }

    this.accionConfirmacion.set(null);
  }
  formatearFecha(fecha: string): string {

    const partes = fecha.slice(0, 10).split('-');

    if (partes.length !== 3) {
      return fecha;
    }

    return `${partes[2]}/${partes[1]}/${partes[0]}`;
  }

  formatearFechaHora(fechaUtc: string): string {

    const fecha = new Date(fechaUtc);

    if (Number.isNaN(fecha.getTime())) {
      return 'Fecha no disponible';
    }

    return fecha.toLocaleString('es-GT', {
      timeZone: 'America/Guatemala',
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false
    });
  }

  private leerError(error: unknown): string {

    if (error instanceof HttpErrorResponse) {

      if (error.status === 401) {
        return 'La sesión no es válida. Inicia sesión nuevamente.';
      }

      if (error.status === 403) {
        return 'No tienes autorización para realizar esta operación.';
      }

      if (error.status === 404) {
        return 'La solicitud no existe o no está disponible.';
      }

      if (error.status === 409) {
        return 'La solicitud ya fue resuelta o existe un conflicto. Actualiza la bandeja.';
      }

      if (error.status === 0) {
        return 'No fue posible comunicar con la API.';
      }

      if (
        error.error &&
        typeof error.error.message === 'string'
      ) {
        return error.error.message;
      }
    }

    return 'No fue posible completar la operación.';
  }
}