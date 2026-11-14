import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';

interface Clase {
  horarioCursoId: number;
  curso: string;
  grupoId: number;
  fecha: string;
  estado: string | null;
}

interface Estudiante {
  inscripcionId: number;
  nombre: string;
}

interface DetalleClase {
  horarioCursoId: number;
  curso: string;
  fecha: string;
  sesionClaseId: number | null;
  estado: string | null;
  estudiantes: Estudiante[] | null;
  actividades: { actividadId: number; tipo: string; titulo: string; descripcion: string }[] | null;
  incidencias: { incidenciaId: number; inscripcionId: number | null; descripcion: string }[] | null;
}

type Accion = 'ABRIR' | 'ACTIVIDAD' | 'INCIDENCIA' | 'CERRAR';

@Component({
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './mis-clases-page.html',
  styleUrl: './mis-clases-page.scss'
})
export class MisClasesPage {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly url = '/api/mis-clases';

  readonly hoy = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'America/Guatemala'
  }).format(new Date());

  readonly clases = signal<Clase[]>([]);
  readonly detalle = signal<DetalleClase | null>(null);
  readonly consultado = signal(false);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly mensaje = signal('');
  readonly tipos = [
    { valor: 'TEMA', etiqueta: 'Tema' },
    { valor: 'TAREA', etiqueta: 'Tarea' },
    { valor: 'EJERCICIO', etiqueta: 'Ejercicio' },
    { valor: 'ACTIVIDAD_CLASE', etiqueta: 'Actividad de clase' }
  ];

  fecha = this.hoy;
  tipo = 'TEMA';
  titulo = '';
  descripcion = '';
  incidencia = '';
  inscripcionId: number | null = null;

  cambiarFecha(fecha: string): void {
    this.fecha = fecha;
    this.clases.set([]);
    this.detalle.set(null);
    this.consultado.set(false);
    this.mensaje.set('');
    this.error.set('');
    this.limpiarFormularios();
  }

  fechaVisible(iso: string): string {
    if (!iso) return '';
    const [anio, mes, dia] = iso.split('-');
    return `${dia}/${mes}/${anio}`;
  }

  consultar(): void {
    if (this.ocupado() || !this.fecha || this.fecha > this.hoy) return;
    this.detalle.set(null);
    this.mensaje.set('');
    this.limpiarFormularios();
    this.ejecutar(this.http.get<Clase[]>(this.url, { params: { fecha: this.fecha } }), clases => {
      this.clases.set(clases);
      this.consultado.set(true);
    });
  }

  seleccionar(clase: Clase): void {
    if (this.ocupado() || clase.fecha !== this.fecha) return;
    this.detalle.set(null);
    this.mensaje.set('');
    this.limpiarFormularios();
    this.cargarDetalle(clase.horarioCursoId, clase.fecha);
  }

  guardar(accion: Accion): void {
    const clase = this.detalle();
    if (!clase || this.ocupado() || clase.fecha !== this.fecha) return;
    if (accion === 'ABRIR' ? clase.sesionClaseId !== null : clase.estado !== 'BORRADOR') return;
    if (accion === 'ACTIVIDAD' && (!this.titulo.trim() || !this.descripcion.trim())) return;
    if (accion === 'INCIDENCIA' && !this.incidencia.trim()) return;

    const datos = accion === 'ACTIVIDAD'
      ? { tipo: this.tipo, titulo: this.titulo.trim(), descripcion: this.descripcion.trim() }
      : accion === 'INCIDENCIA'
        ? { descripcion: this.incidencia.trim(), inscripcionId: this.inscripcionId }
        : {};

    const mensajes: Record<Accion, string> = {
      ABRIR: 'Sesión abierta.',
      ACTIVIDAD: 'Actividad registrada.',
      INCIDENCIA: 'Incidencia registrada.',
      CERRAR: 'Sesión cerrada.'
    };

    this.mensaje.set('');
    this.ejecutar(
      this.http.post<{ estado: string; sesionClaseId: number }>(
        `${this.url}/${clase.horarioCursoId}/sesion`,
        { fecha: clase.fecha, accion, ...datos }
      ),
      resultado => {
        this.detalle.set({ ...clase, ...resultado });
        this.clases.update(filas => filas.map(fila => fila.horarioCursoId === clase.horarioCursoId
          ? { ...fila, estado: resultado.estado }
          : fila));
        if (accion === 'ACTIVIDAD' || accion === 'INCIDENCIA') this.limpiarFormularios();
        this.mensaje.set(mensajes[accion]);
        this.cargarDetalle(clase.horarioCursoId, clase.fecha);
      }
    );
  }

  nombreEstudiante(detalle: DetalleClase, id: number | null): string {
    if (id === null) return 'Todo el grupo';
    return detalle.estudiantes?.find(estudiante => estudiante.inscripcionId === id)?.nombre
      ?? `Inscripción ${id}`;
  }

  private cargarDetalle(horarioCursoId: number, fecha: string): void {
    this.ejecutar(
      this.http.get<DetalleClase>(`${this.url}/${horarioCursoId}`, { params: { fecha } }),
      detalle => this.detalle.set(detalle)
    );
  }

  private limpiarFormularios(): void {
    this.tipo = 'TEMA';
    this.titulo = '';
    this.descripcion = '';
    this.incidencia = '';
    this.inscripcionId = null;
  }

  private ejecutar<T>(solicitud: Observable<T>, completar: (valor: T) => void): void {
    this.ocupado.set(true);
    this.error.set('');
    solicitud.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: valor => {
        this.ocupado.set(false);
        completar(valor);
      },
      error: (error: HttpErrorResponse) => {
        this.ocupado.set(false);
        this.error.set(error.error?.message ?? `No se pudo completar la operación (HTTP ${error.status}).`);
      }
    });
  }
}
