import {
  ChangeDetectorRef,
  Component,
  DestroyRef,
  inject,
  OnInit
} from '@angular/core';

import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize, Subscription } from 'rxjs';

import {
  AttendanceRequestsApiService,
  DetalleSolicitudPendiente,
  SolicitudPendiente
} from './attendance-requests-api.service';

@Component({
  selector: 'app-attendance-requests-page',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink
  ],
  templateUrl: './attendance-requests-page.html',
  styleUrl: './attendance-requests-page.scss'
})
export class AttendanceRequestsPage implements OnInit {

  private readonly api = inject(AttendanceRequestsApiService);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly destroyRef = inject(DestroyRef);

  private listaRequest?: Subscription;
  private detalleRequest?: Subscription;

  solicitudes: SolicitudPendiente[] = [];
  seleccionada: SolicitudPendiente | null = null;
  detalle: DetalleSolicitudPendiente | null = null;

  cargandoLista = false;
  cargandoDetalle = false;
  aprobando = false;

  comentario = '';
  confirmado = false;

  errorLista = '';
  errorDetalle = '';
  errorAprobacion = '';
  mensajeExito = '';

  ngOnInit(): void {
    this.cargarPendientes();
  }

  cargarPendientes(): void {

    this.listaRequest?.unsubscribe();
    this.detalleRequest?.unsubscribe();

    this.solicitudes = [];
    this.seleccionada = null;
    this.detalle = null;

    this.comentario = '';
    this.confirmado = false;

    this.errorLista = '';
    this.errorDetalle = '';
    this.errorAprobacion = '';

    this.cargandoDetalle = false;
    this.cargandoLista = true;

    this.listaRequest = this.api.obtenerPendientes()
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => {
          this.cargandoLista = false;
          this.cdr.markForCheck();
        })
      )
      .subscribe({
        next: solicitudes => {
          this.solicitudes = solicitudes;
          this.cdr.markForCheck();
        },
        error: error => {
          this.errorLista = this.obtenerMensajeError(error);
          this.cdr.markForCheck();
        }
      });
  }

  seleccionarSolicitud(solicitud: SolicitudPendiente): void {

    if (this.aprobando || this.cargandoLista) {
      return;
    }

    this.detalleRequest?.unsubscribe();

    this.seleccionada = solicitud;
    this.detalle = null;

    this.comentario = '';
    this.confirmado = false;

    this.errorDetalle = '';
    this.errorAprobacion = '';
    this.mensajeExito = '';

    this.cargandoDetalle = true;

    const solicitudId = solicitud.solicitudId;

    this.detalleRequest = this.api.obtenerDetalle(solicitudId)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => {
          if (this.seleccionada?.solicitudId === solicitudId) {
            this.cargandoDetalle = false;
          }

          this.cdr.markForCheck();
        })
      )
      .subscribe({
        next: respuesta => {
          if (this.seleccionada?.solicitudId === solicitudId) {
            this.detalle = respuesta;
          }

          this.cdr.markForCheck();
        },
        error: error => {
          if (this.seleccionada?.solicitudId === solicitudId) {
            this.errorDetalle = this.obtenerMensajeError(error);
          }

          this.cdr.markForCheck();
        }
      });
  }

  get puedeAprobar(): boolean {

    if (
      this.aprobando ||
      this.cargandoDetalle ||
      !this.confirmado ||
      this.comentario.trim().length < 10 ||
      this.detalle === null ||
      this.seleccionada === null
    ) {
      return false;
    }

    return (
      this.detalle.solicitud.solicitudId ===
        this.seleccionada.solicitudId &&
      this.detalle.detalle.length > 0 &&
      this.detalle.detalle.length ===
        this.detalle.solicitud.totalDetalles
    );
  }

  aprobarSolicitud(): void {

    if (
      !this.puedeAprobar ||
      this.seleccionada === null
    ) {
      return;
    }

    const solicitudId = this.seleccionada.solicitudId;
    const comentario = this.comentario.trim();

    this.aprobando = true;
    this.errorAprobacion = '';
    this.mensajeExito = '';

    this.api.aprobar(solicitudId, comentario)
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => {
          this.aprobando = false;
          this.cdr.markForCheck();
        })
      )
      .subscribe({
        next: respuesta => {

          const estado =
            respuesta.request?.estadoSolicitud;

          if (estado && estado !== 'APROBADA') {
            this.errorAprobacion =
              'La API no confirmó el estado APROBADA.';
            this.cdr.markForCheck();
            return;
          }

          const cantidad =
            respuesta.request?.cantidadAsistenciasOficiales;

          this.mensajeExito =
            `La solicitud ${solicitudId} fue aprobada.` +
            (
              cantidad !== undefined
                ? ` Asistencias oficiales: ${cantidad}.`
                : ''
            );

          this.cargarPendientes();
          this.cdr.markForCheck();
        },
        error: error => {
          this.errorAprobacion =
            this.obtenerMensajeError(error);

          this.cdr.markForCheck();
        }
      });
  }

  formatearFecha(fecha: string): string {

    const partes = fecha.substring(0, 10).split('-');

    if (partes.length !== 3) {
      return fecha;
    }

    return `${partes[2]}/${partes[1]}/${partes[0]}`;
  }

  etiquetaEstado(estado: string): string {

    switch (estado) {
      case 'PRESENTE':
        return 'Presente';

      case 'AUSENTE':
        return 'Ausente';

      case 'TARDANZA':
        return 'Tardanza';

      case 'AUSENCIA_JUSTIFICADA':
        return 'Ausencia justificada';

      default:
        return estado;
    }
  }

  private obtenerMensajeError(error: unknown): string {

    if (error instanceof HttpErrorResponse) {

      if (error.status === 0) {
        return 'No fue posible conectar con la API.';
      }

      if (error.status === 401) {
        return 'La sesión expiró. Inicia sesión nuevamente.';
      }

      if (error.status === 403) {
        return 'No tienes permiso para esta operación.';
      }

      if (error.status === 404) {
        return 'La solicitud ya no está pendiente o no existe.';
      }

      if (error.status === 409) {
        return 'La solicitud cambió de estado. Actualiza el listado.';
      }

      const mensaje = error.error?.message;

      if (typeof mensaje === 'string' && mensaje.trim()) {
        return mensaje;
      }

      return `La API respondió con HTTP ${error.status}.`;
    }

    return 'Ocurrió un error inesperado.';
  }
}