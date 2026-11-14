import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';

interface Correccion {
  correccionDirectaId: number;
  estadoAnterior: string;
  observacionAnterior: string | null;
  estadoNuevo: string;
  observacionNueva: string | null;
  motivo: string;
  ejecutadoPor: string;
  autorizadoPor: string;
  corregidoEnUtc: string;
}

interface Asistencia {
  asistenciaEstudianteId: number;
  fecha: string;
  estudiante: string;
  estado: string;
  observacion: string | null;
  version: string;
  historial: Correccion[];
}

@Component({
  standalone: true,
  imports: [DatePipe, FormsModule, RouterLink],
  templateUrl: './attendance-direct-correction-page.html',
  styleUrl: './attendance-direct-correction-page.scss'
})
export class AttendanceDirectCorrectionPage {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly api = '/api/attendance/direct-corrections';

  readonly hoy = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'America/Guatemala'
  }).format(new Date());
  readonly estados = ['PRESENTE', 'AUSENTE', 'TARDANZA', 'AUSENCIA_JUSTIFICADA'];
  readonly registro = signal<Asistencia | null>(null);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly mensaje = signal('');

  fecha = this.hoy;
  asistenciaId: number | null = null;
  estado = '';
  observacion = '';
  motivo = '';

  fechaVisible(iso: string): string {
    return iso ? iso.split('-').reverse().join('/') : 'dd/mm/yyyy';
  }

  cambiarBusqueda(): void {
    this.registro.set(null);
    this.mensaje.set('');
    this.error.set('');
  }

  buscar(): void {
    const id = this.asistenciaId;
    if (this.ocupado() || id === null || !Number.isSafeInteger(id)
        || id <= 0 || !this.fecha || this.fecha > this.hoy) return;

    this.cambiarBusqueda();
    this.cargar(id, this.fecha);
  }

  guardar(): void {
    const actual = this.registro();
    if (this.ocupado() || !actual || !this.motivo.trim()
        || (this.estado === 'AUSENCIA_JUSTIFICADA' && !this.observacion.trim())) return;

    this.mensaje.set('');
    this.ejecutar(this.http.post(`${this.api}/${actual.asistenciaEstudianteId}`, {
      fecha: actual.fecha,
      version: actual.version,
      estadoNuevo: this.estado,
      observacionNueva: this.observacion.trim() || null,
      motivo: this.motivo.trim()
    }), () => {
      this.registro.set(null);
      this.mensaje.set('Corrección guardada.');
      this.cargar(actual.asistenciaEstudianteId, actual.fecha);
    });
  }

  private cargar(id: number, fecha: string): void {
    this.ejecutar(this.http.get<Asistencia>(`${this.api}/${id}`, { params: { fecha } }), dato => {
      this.estado = dato.estado;
      this.observacion = dato.observacion ?? '';
      this.motivo = '';
      this.registro.set(dato);
    });
  }

  private ejecutar<T>(solicitud: Observable<T>, completar: (dato: T) => void): void {
    this.ocupado.set(true);
    this.error.set('');
    solicitud.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: dato => {
        this.ocupado.set(false);
        completar(dato);
      },
      error: (error: HttpErrorResponse) => {
        this.ocupado.set(false);
        if (error.status === 409) {
          this.registro.set(null);
          this.error.set('El registro cambió. Pulsa Consultar antes de volver a corregir.');
          return;
        }
        this.error.set(error.error?.message ?? `No se pudo completar la operación (HTTP ${error.status}).`);
      }
    });
  }
}