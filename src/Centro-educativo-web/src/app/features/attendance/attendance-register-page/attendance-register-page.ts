import { ChangeDetectorRef, Component, DestroyRef, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize, Subscription } from 'rxjs';

import {
  AttendanceAssignedGroup,
  AttendanceRegisterApiService,
  AttendanceStatus,
  AttendanceStudent,
  CreateRetroactiveAttendanceRequest
} from './attendance-register-api.service';

interface EditableAttendanceStudent extends AttendanceStudent {
  estado: AttendanceStatus;
  observacion: string;
}

@Component({
  selector: 'app-attendance-register-page',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink
  ],
  templateUrl: './attendance-register-page.html',
  styleUrl: './attendance-register-page.scss'
})
export class AttendanceRegisterPage {

  private readonly api = inject(AttendanceRegisterApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly cdr = inject(ChangeDetectorRef);

  private gruposRequest?: Subscription;
  private estudiantesRequest?: Subscription;

  readonly hoyGuatemala = this.obtenerFechaGuatemala();

  readonly estados: {
    valor: AttendanceStatus;
    etiqueta: string;
  }[] = [
    { valor: 'PRESENTE', etiqueta: 'Presente' },
    { valor: 'AUSENTE', etiqueta: 'Ausente' },
    { valor: 'TARDANZA', etiqueta: 'Tardanza' },
    {
      valor: 'AUSENCIA_JUSTIFICADA',
      etiqueta: 'Ausencia justificada'
    }
  ];

  fecha = '';
  fechaTexto = '';
  grupoSeleccionadoId: number | null = null;
  motivo = '';
  confirmado = false;

  grupos: AttendanceAssignedGroup[] = [];
  estudiantes: EditableAttendanceStudent[] = [];

  cargandoGrupos = false;
  cargandoEstudiantes = false;
  guardando = false;
  solicitudEnviada = false;

  mensajeError = '';
  mensajeExito = '';

  get esRetroactiva(): boolean {
    return this.fecha.length > 0 &&
      this.fecha < this.hoyGuatemala;
  }

  get puedeEnviar(): boolean {
    return (this.esRetroactiva || this.fecha === this.hoyGuatemala) &&
      this.grupoSeleccionadoId !== null &&
      this.estudiantes.length > 0 &&
      !this.cargandoGrupos &&
      !this.cargandoEstudiantes &&
      !this.guardando &&
      !this.solicitudEnviada &&
      this.confirmado &&
      (!this.esRetroactiva || this.motivo.trim().length >= 10) &&
      this.estudiantes.every(e =>
        e.estado !== 'AUSENCIA_JUSTIFICADA' ||
        e.observacion.trim().length > 0
      );
  }

  alSeleccionarFechaCalendario(fechaSeleccionada: string): void {
    this.fechaTexto =
      this.formatearFechaVisible(fechaSeleccionada);

    if (this.fecha === fechaSeleccionada) {
      return;
    }

    this.fecha = fechaSeleccionada;
    this.alCambiarFecha();
  }

  abrirCalendario(calendario: HTMLInputElement): void {
    if (this.guardando || this.solicitudEnviada) {
      return;
    }

    if (typeof calendario.showPicker === 'function') {
      calendario.showPicker();
    } else {
      calendario.focus();
    }
  }

  alEditarFechaTexto(): void {
    if (this.fecha !== '') {
      this.fecha = '';
      this.alCambiarFecha();
    }

    this.mensajeError = '';
  }

  validarFechaTexto(): void {
    const texto = this.fechaTexto.trim();

    if (texto === '') {
      this.fecha = '';
      this.alCambiarFecha();
      return;
    }

    const partes = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(texto);

    if (!partes) {
      this.fecha = '';
      this.alCambiarFecha();
      this.mensajeError =
        'Ingrese la fecha en formato DD/MM/YYYY.';
      return;
    }

    const dia = Number(partes[1]);
    const mes = Number(partes[2]);
    const anio = Number(partes[3]);

    const comprobacion = new Date(
      Date.UTC(anio, mes - 1, dia)
    );

    const esValida =
      anio >= 1000 &&
      comprobacion.getUTCFullYear() === anio &&
      comprobacion.getUTCMonth() === mes - 1 &&
      comprobacion.getUTCDate() === dia;

    if (!esValida) {
      this.fecha = '';
      this.alCambiarFecha();
      this.mensajeError =
        'La fecha indicada no existe.';
      return;
    }

    const yyyy = String(anio).padStart(4, '0');
    const mm = String(mes).padStart(2, '0');
    const dd = String(dia).padStart(2, '0');

    const nuevaFecha = `${yyyy}-${mm}-${dd}`;

    if (this.fecha === nuevaFecha) {
      this.fechaTexto =
        this.formatearFechaVisible(nuevaFecha);
      return;
    }

    this.fecha = nuevaFecha;
    this.fechaTexto =
      this.formatearFechaVisible(nuevaFecha);

    this.alCambiarFecha();
  }

  private formatearFechaVisible(fechaIso: string): string {
    const partes =
      /^(\d{4})-(\d{2})-(\d{2})$/.exec(fechaIso);

    if (!partes) {
      return '';
    }

    return `${partes[3]}/${partes[2]}/${partes[1]}`;
  }

  alCambiarFecha(): void {
    this.gruposRequest?.unsubscribe();
    this.estudiantesRequest?.unsubscribe();

    this.grupos = [];
    this.estudiantes = [];
    this.grupoSeleccionadoId = null;
    this.confirmado = false;
    this.solicitudEnviada = false;
    this.mensajeError = '';
    this.mensajeExito = '';
    this.cargandoGrupos = false;
    this.cargandoEstudiantes = false;

    if (!this.fecha) {
      return;
    }

    if (this.fecha > this.hoyGuatemala) {
      this.mensajeError = 'No se permiten fechas futuras.';
      return;
    }

    const fechaConsultada = this.fecha;

    this.cargandoGrupos = true;

    this.gruposRequest = this.api.getGroups(fechaConsultada)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cdr.markForCheck()))
      .subscribe({
        next: grupos => {
          if (this.fecha !== fechaConsultada) {
            return;
          }

          this.grupos = grupos;
          this.cargandoGrupos = false;

          if (grupos.length === 0) {
            this.mensajeError =
              'No tiene grupos autorizados para esta fecha.';
          }
        },
        error: (error: HttpErrorResponse) => {
          if (this.fecha !== fechaConsultada) {
            return;
          }

          this.cargandoGrupos = false;
          this.mensajeError = this.describirError(error);
        }
      });
  }

  alCambiarGrupo(): void {
    this.estudiantesRequest?.unsubscribe();

    this.estudiantes = [];
    this.confirmado = false;
    this.solicitudEnviada = false;
    this.mensajeError = '';
    this.mensajeExito = '';
    this.cargandoEstudiantes = false;

    if (this.grupoSeleccionadoId === null || !this.fecha) {
      return;
    }

    const grupoConsultado = this.grupoSeleccionadoId;
    const fechaConsultada = this.fecha;

    this.cargandoEstudiantes = true;

    this.estudiantesRequest = this.api.getStudents(
      grupoConsultado,
      fechaConsultada
    )
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cdr.markForCheck()))
      .subscribe({
        next: estudiantes => {
          if (
            this.fecha !== fechaConsultada ||
            this.grupoSeleccionadoId !== grupoConsultado
          ) {
            return;
          }

          this.estudiantes = estudiantes.map(e => ({
            ...e,
            estado: 'PRESENTE' as AttendanceStatus,
            observacion: ''
          }));

          this.cargandoEstudiantes = false;

          if (estudiantes.length === 0) {
            this.mensajeError =
              'No se encontraron estudiantes inscritos.';
          }
        },
        error: (error: HttpErrorResponse) => {
          if (
            this.fecha !== fechaConsultada ||
            this.grupoSeleccionadoId !== grupoConsultado
          ) {
            return;
          }

          this.cargandoEstudiantes = false;
          this.mensajeError = this.describirError(error);
        }
      });
  }

  enviarSolicitud(): void {
    if (!this.puedeEnviar || this.grupoSeleccionadoId === null) {
      return;
    }

    const identificadores = this.estudiantes.map(
      e => e.inscripcionEstudianteId
    );

    if (new Set(identificadores).size !== identificadores.length) {
      this.mensajeError =
        'Se detectaron estudiantes duplicados.';
      return;
    }

    const request: CreateRetroactiveAttendanceRequest = {
      gradoSeccionCicloId: this.grupoSeleccionadoId,
      fechaAsistencia: this.fecha,
      motivo: this.motivo.trim(),
      detalle: this.estudiantes.map(e => ({
        inscripcionEstudianteId: e.inscripcionEstudianteId,
        estado: e.estado,
        observacion: e.observacion.trim() || null
      }))
    };

    this.guardando = true;
    this.mensajeError = '';
    this.mensajeExito = '';

    const retroactiva = this.esRetroactiva;
    const envio = retroactiva
      ? this.api.createRetroactiveRequest(request)
      : this.api.registerDaily(request);

    envio
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cdr.markForCheck()))
      .subscribe({
        next: () => {
          this.guardando = false;
          this.solicitudEnviada = true;
          this.confirmado = false;

          this.mensajeExito =
            retroactiva
              ? 'Solicitud retroactiva registrada. Queda pendiente de aprobación por Secretaría.'
              : 'Asistencia del día guardada correctamente.';

        },
        error: (error: HttpErrorResponse) => {
          this.guardando = false;
          this.mensajeError = this.describirError(error);
        }
      });
  }

  contarEstado(estado: AttendanceStatus): number {
    return this.estudiantes.filter(
      e => e.estado === estado
    ).length;
  }

  private obtenerFechaGuatemala(): string {
    const partes = new Intl.DateTimeFormat(
      'en-US',
      {
        timeZone: 'America/Guatemala',
        year: 'numeric',
        month: '2-digit',
        day: '2-digit'
      }
    ).formatToParts(new Date());

    const valor = (tipo: string): string =>
      partes.find(p => p.type === tipo)?.value ?? '';

    return `${valor('year')}-${valor('month')}-${valor('day')}`;
  }

  private describirError(error: HttpErrorResponse): string {
    switch (error.status) {
      case 0:
        return 'No fue posible conectar con la API.';
      case 400:
        return 'La solicitud no cumple las reglas académicas. Revise fecha, grupo y detalles.';
      case 401:
        return 'La sesión ha expirado. Inicie sesión nuevamente.';
      case 403:
        return 'No tiene autorización para esta operación.';
      case 404:
        return 'No se encontró el recurso solicitado.';
      case 409:
        return 'Existe un conflicto con los registros de asistencia.';
      default:
        return `No fue posible completar la operación. HTTP ${error.status}.`;
    }
  }
}