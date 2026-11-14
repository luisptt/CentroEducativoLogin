import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { SessionApiService } from '../../../core/session/session-api.service';

interface PlanificacionFila {
  asignacionId?: number;
  periodoId?: number;
  ofertaCursoId: number;
  planificacionVersionId: number | null;
  numeroVersion: number | null;
  nombreBimestre: string;
  fechaInicio: string;
  fechaFin: string;
  estado: string | null;
  archivo: string | null;
  observacion: string | null;
  docente?: string;
}

@Component({
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './planificaciones-page.html',
  styleUrl: './planificaciones-page.scss'
})
export class PlanificacionesPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly api = '/api/planificaciones';
  private readonly maxBytes = 10 * 1024 * 1024;

  readonly maestro = signal(false);
  readonly direccion = signal(false);
  readonly filas = signal<PlanificacionFila[]>([]);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly mensaje = signal('');
  readonly revision = signal<PlanificacionFila | null>(null);
  observacion = '';

  ngOnInit(): void {
    this.ejecutar(this.session.getCurrentSession(), sesion => {
      this.maestro.set(sesion.roles.includes('Maestro'));
      this.direccion.set(sesion.roles.includes('Director'));
      this.consultar(this.direccion());
    });
  }

  consultandoDireccion = false;

  consultar(direccion: boolean): void {
    this.consultandoDireccion = direccion;
    this.revision.set(null);
    const recurso = direccion ? 'bandeja' : 'mis-asignaciones';
    this.ejecutar(this.http.get<PlanificacionFila[]>(`${this.api}/${recurso}`),
      filas => this.filas.set(filas));
  }

  fechaVisible(iso: string): string {
    const [anio, mes, dia] = iso.split('-');
    return `${dia}/${mes}/${anio}`;
  }

  cargar(fila: PlanificacionFila, archivo: File | undefined): void {
    if (!fila.asignacionId || !fila.periodoId || !archivo) return;

    if (!/\.pdf$/i.test(archivo.name) || archivo.size === 0 || archivo.size > this.maxBytes) {
      this.error.set('Selecciona un PDF de hasta 10 MB.');
      return;
    }

    const datos = new FormData();
    datos.append('asignacionId', String(fila.asignacionId));
    datos.append('periodoId', String(fila.periodoId));
    datos.append('archivo', archivo);

    this.guardar(`${this.api}/cargar`, datos, 'PDF guardado como pendiente.');
  }

  enviar(fila: PlanificacionFila): void {
    if (fila.planificacionVersionId === null) return;

    this.guardar(`${this.api}/versiones/${fila.planificacionVersionId}/enviar`,
      null, 'Planificación enviada a Dirección.');
  }

  abrirRevision(fila: PlanificacionFila): void {
    this.mensaje.set('');
    this.error.set('');
    this.observacion = '';
    this.revision.set(fila);
  }

  resolver(resultado: 'APROBADO' | 'NO_APROBADO'): void {
    const id = this.revision()?.planificacionVersionId;
    if (id == null) return;

    this.guardar(`${this.api}/versiones/${id}/revisar`,
      { resultado, observacion: this.observacion.trim() || null },
      resultado === 'APROBADO' ? 'Planificación aprobada.' : 'Revisión guardada como no aprobada.');
  }

  descargar(fila: PlanificacionFila): void {
    if (fila.planificacionVersionId === null) return;

    this.ejecutar(
      this.http.get(`${this.api}/versiones/${fila.planificacionVersionId}/pdf`,
        { responseType: 'blob' }),
      archivo => {
        const url = URL.createObjectURL(archivo);
        const enlace = document.createElement('a');
        enlace.href = url;
        enlace.download = fila.archivo ?? 'planificacion.pdf';
        enlace.click();
        window.setTimeout(() => URL.revokeObjectURL(url), 1000);
      }
    );
  }

  private guardar(url: string, datos: unknown, mensaje: string): void {
    this.mensaje.set('');
    this.ejecutar(this.http.post(url, datos), () => {
      this.mensaje.set(mensaje);
      this.consultar(this.consultandoDireccion);
    });
  }

  private ejecutar<T>(solicitud: Observable<T>, alCompletar: (valor: T) => void): void {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set('');

    solicitud.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: valor => {
        this.ocupado.set(false);
        alCompletar(valor);
      },
      error: (error: HttpErrorResponse) => {
        this.ocupado.set(false);
        if (error.error instanceof Blob) {
          this.error.set(`No se pudo descargar el PDF (HTTP ${error.status}).`);
          return;
        }
        this.error.set(error.error?.message ?? `No se pudo completar la operación (HTTP ${error.status}).`);
      }
    });
  }
}
