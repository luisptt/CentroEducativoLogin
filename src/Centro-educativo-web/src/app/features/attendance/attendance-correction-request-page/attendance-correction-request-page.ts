import {
  ChangeDetectorRef,
  Component,
  DestroyRef,
  ElementRef,
  ViewChild,
  inject
} from '@angular/core';

import {
  FormsModule
} from '@angular/forms';

import {
  RouterLink
} from '@angular/router';

import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  takeUntilDestroyed
} from '@angular/core/rxjs-interop';

import {
  finalize
} from 'rxjs';

import {
  AttendanceRegisterApiService,
  AttendanceAssignedGroup
} from '../attendance-register-page/attendance-register-api.service';

import {
  AttendanceCorrectionsApiService
} from '../Shared/attendance-corrections-api.service';

import {
  AttendanceCorrectionState,
  TeacherOfficialAttendanceRecord,
  CreateAttendanceCorrectionResponse
} from '../Shared/attendance-corrections.models';

@Component({
  selector: 'app-attendance-correction-request-page',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink
  ],
  templateUrl: './attendance-correction-request-page.html',
  styleUrl: './attendance-correction-request-page.scss'
})
export class AttendanceCorrectionRequestPage {

  private readonly registerApi =
    inject(AttendanceRegisterApiService);

  private readonly correctionsApi =
    inject(AttendanceCorrectionsApiService);

  private readonly destroyRef =
    inject(DestroyRef);

  private readonly changeDetectorRef =
    inject(ChangeDetectorRef);

  @ViewChild('calendarioNativo')
  private calendarioNativo?: ElementRef<HTMLInputElement>;

  readonly estados: readonly AttendanceCorrectionState[] = [
    'PRESENTE',
    'AUSENTE',
    'TARDANZA',
    'AUSENCIA_JUSTIFICADA'
  ];

  readonly fechaActualGuatemala =
    this.obtenerFechaGuatemala();

  fechaTexto = '';
  fecha = '';
  fechaCalendario = '';

  grupoId: number | null = null;
  asistenciaId: number | null = null;

  estadoSolicitado: AttendanceCorrectionState | '' = '';
  observacionSolicitada = '';
  motivo = '';

  grupos: AttendanceAssignedGroup[] = [];

  asistencias: TeacherOfficialAttendanceRecord[] = [];

  cargandoGrupos = false;
  cargandoAsistencias = false;
  enviando = false;

  error: string | null = null;

  resultado:
    CreateAttendanceCorrectionResponse['request'] | null = null;

  get asistenciaSeleccionada():
    TeacherOfficialAttendanceRecord | null {

    return this.asistencias.find(
      item => item.asistenciaEstudianteId === this.asistenciaId
    ) ?? null;
  }

  cambiarFechaTexto(texto: string): void {

    // Se aceptan digitos y separadores.
    // El campo visible siempre usa DD/MM/YYYY.
    const numeros = texto.replace(/\D/g, '').slice(0, 8);

    const dia = numeros.slice(0, 2);
    const mes = numeros.slice(2, 4);
    const anio = numeros.slice(4, 8);

    this.fechaTexto = [dia, mes, anio]
      .filter(parte => parte.length > 0)
      .join('/');

    // La API sigue recibiendo YYYY-MM-DD.
    this.fecha = this.convertirFechaIso(this.fechaTexto) ?? '';

    this.fechaCalendario = this.fecha;

    this.grupos = [];
    this.grupoId = null;

    this.limpiarSeleccion();
  }

  seleccionarFechaCalendario(fechaIso: string): void {

    if (!/^\d{4}-\d{2}-\d{2}$/.test(fechaIso)) {
      return;
    }

    const [anio, mes, dia] = fechaIso.split('-');

    this.cambiarFechaTexto(`${dia}/${mes}/${anio}`);
  }

  abrirCalendario(): void {

    if (
      this.cargandoGrupos ||
      this.cargandoAsistencias ||
      this.enviando
    ) {
      return;
    }

    const calendario = this.calendarioNativo?.nativeElement;

    if (!calendario) {
      return;
    }

    try {
      calendario.showPicker();
    }
    catch {
      calendario.focus();
      calendario.click();
    }
  }

  private convertirFechaIso(texto: string): string | null {

    const coincidencia =
      /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(texto);

    if (!coincidencia) {
      return null;
    }

    const dia = Number(coincidencia[1]);
    const mes = Number(coincidencia[2]);
    const anio = Number(coincidencia[3]);

    if (
      anio < 1 ||
      mes < 1 ||
      mes > 12 ||
      dia < 1 ||
      dia > 31
    ) {
      return null;
    }

    const fecha = new Date(
      Date.UTC(anio, mes - 1, dia)
    );

    if (
      fecha.getUTCFullYear() !== anio ||
      fecha.getUTCMonth() !== mes - 1 ||
      fecha.getUTCDate() !== dia
    ) {
      return null;
    }

    return `${String(anio).padStart(4, '0')}-${String(mes).padStart(2, '0')}-${String(dia).padStart(2, '0')}`;
  }

  cambiarGrupo(grupoId: number | null): void {

    this.grupoId = grupoId;
    this.limpiarSeleccion();
  }

  cambiarAsistencia(asistenciaId: number | null): void {

    this.asistenciaId = asistenciaId;
    this.estadoSolicitado = '';
    this.observacionSolicitada = '';
    this.motivo = '';

    this.error = null;
    this.resultado = null;
  }

  cargarGrupos(): void {

    if (
      this.cargandoGrupos ||
      this.cargandoAsistencias ||
      this.enviando
    ) {
      return;
    }

    if (!this.esFechaHistoricaValida(this.fecha)) {
      this.error =
        'Selecciona una fecha válida anterior al día actual en Guatemala.';
      return;
    }

    this.error = null;
    this.grupos = [];
    this.grupoId = null;
    this.limpiarSeleccion();

    this.cargandoGrupos = true;

    this.registerApi.getGroups(this.fecha)
      .pipe(
        finalize(() => {
          this.cargandoGrupos = false;
          this.changeDetectorRef.markForCheck();
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: grupos => {
          this.grupos = grupos;
        },
        error: error => {
          this.grupos = [];
          this.error = this.leerError(error);
        }
      });
  }

  cargarAsistencias(): void {

    if (
      this.cargandoGrupos ||
      this.cargandoAsistencias ||
      this.enviando
    ) {
      return;
    }

    const grupoId = this.grupoId;

    if (
      grupoId === null ||
      !this.grupos.some(
        grupo => grupo.gradoSeccionCicloId === grupoId
      )
    ) {
      this.error = 'Selecciona un grupo asignado.';
      return;
    }

    if (!this.esFechaHistoricaValida(this.fecha)) {
      this.error = 'La fecha seleccionada no es válida.';
      return;
    }

    this.error = null;
    this.limpiarSeleccion();

    this.cargandoAsistencias = true;

    this.correctionsApi
      .getOfficialAttendance(grupoId, this.fecha)
      .pipe(
        finalize(() => {
          this.cargandoAsistencias = false;
          this.changeDetectorRef.markForCheck();
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: registros => {
          this.asistencias = registros;
        },
        error: error => {
          this.asistencias = [];
          this.error = this.leerError(error);
        }
      });
  }

  enviarSolicitud(): void {

    if (this.enviando || this.resultado) {
      return;
    }

    this.error = null;

    const asistencia = this.asistenciaSeleccionada;

    if (!this.esFechaHistoricaValida(this.fecha)) {
      this.error = 'La fecha debe ser histórica y válida.';
      return;
    }

    if (!asistencia) {
      this.error = 'Selecciona una asistencia oficial existente.';
      return;
    }

    const estado = this.estadoSolicitado;

    if (!estado || !this.estados.includes(estado as AttendanceCorrectionState)) {
      this.error = 'Selecciona el estado solicitado.';
      return;
    }

    if (estado === asistencia.estado) {
      this.error =
        'El estado solicitado debe ser diferente al estado oficial.';
      return;
    }

    const motivo = this.motivo.trim();

    if (motivo.length < 10 || motivo.length > 500) {
      this.error =
        'El motivo debe contener entre 10 y 500 caracteres.';
      return;
    }

    const observacion = this.observacionSolicitada.trim();

    if (observacion.length > 500) {
      this.error =
        'La observación no debe superar los 500 caracteres.';
      return;
    }

    this.enviando = true;

    this.correctionsApi.createCorrectionRequest({
      fecha: this.fecha,
      asistenciaEstudianteId: asistencia.asistenciaEstudianteId,
      estadoSolicitado: estado as AttendanceCorrectionState,
      observacionSolicitada: observacion || null,
      motivo
    })
      .pipe(
        finalize(() => {
          this.enviando = false;
          this.changeDetectorRef.markForCheck();
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {
          this.resultado = respuesta.request;
          this.error = null;
        },
        error: error => {
          this.error = this.leerError(error);
        }
      });
  }

  private limpiarSeleccion(): void {

    this.asistencias = [];
    this.asistenciaId = null;
    this.estadoSolicitado = '';
    this.observacionSolicitada = '';
    this.motivo = '';

    this.resultado = null;
    this.error = null;
  }

  private esFechaHistoricaValida(fecha: string): boolean {

    if (!/^\d{4}-\d{2}-\d{2}$/.test(fecha)) {
      return false;
    }

    const fechaUtc = new Date(`${fecha}T12:00:00Z`);

    if (Number.isNaN(fechaUtc.getTime())) {
      return false;
    }

    return (
      fechaUtc.toISOString().slice(0, 10) === fecha &&
      fecha < this.fechaActualGuatemala
    );
  }

  private obtenerFechaGuatemala(): string {

    const partes = new Intl.DateTimeFormat('en-US', {
      timeZone: 'America/Guatemala',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit'
    }).formatToParts(new Date());

    const anio = partes.find(p => p.type === 'year')?.value ?? '';
    const mes = partes.find(p => p.type === 'month')?.value ?? '';
    const dia = partes.find(p => p.type === 'day')?.value ?? '';

    return `${anio}-${mes}-${dia}`;
  }

  private leerError(error: unknown): string {

    if (error instanceof HttpErrorResponse) {

      if (error.status === 401) {
        return 'La sesión no es válida. Inicia sesión nuevamente.';
      }

      if (error.status === 403) {
        return 'No tienes autorización para realizar esta operación.';
      }

      if (error.status === 409) {
        return 'La solicitud no pudo registrarse por un conflicto de negocio. Verifica si ya existe una solicitud para esta asistencia.';
      }

      if (error.status === 0) {
        return 'No fue posible comunicarse con la API.';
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
