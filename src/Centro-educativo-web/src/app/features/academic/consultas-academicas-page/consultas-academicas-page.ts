import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';

interface Sesion {
  sesionClaseId: number;
  docenteId: number;
  maestro: string;
  ofertaCursoId: number;
  horarioCursoId: number;
  curso: string;
  grado: string;
  seccion: string;
  estado: string;
  actividades?: { actividadId: number; tipo: string; titulo: string; descripcion?: string }[];
  incidencias?: { incidenciaId: number; alcance: string; descripcion: string }[];
}

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './consultas-academicas-page.html',
  styleUrl: './consultas-academicas-page.scss'
})
export class ConsultasAcademicasPage {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);

  readonly hoy = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'America/Guatemala'
  }).format(new Date());

  fecha = this.hoy;
  readonly fechaConsultada = signal('');
  readonly maestro = signal<number | null>(null);
  readonly clase = signal<number | null>(null);
  readonly sesiones = signal<Sesion[]>([]);
  readonly ocupado = signal(false);
  readonly error = signal('');

  readonly maestros = computed(() => [
    ...new Map(this.sesiones().map(sesion => [sesion.docenteId, sesion.maestro] as const))
  ]);

  readonly clases = computed(() => [
    ...new Map(this.sesiones().map(sesion => [
      sesion.ofertaCursoId, `${sesion.curso} · ${sesion.grado} · ${sesion.seccion}`
    ] as const))
  ]);

  readonly visibles = computed(() => {
    const maestro = this.maestro();
    const clase = this.clase();
    return this.sesiones().filter(sesion =>
      (maestro === null || sesion.docenteId === maestro) &&
      (clase === null || sesion.ofertaCursoId === clase)
    );
  });

  consultar(): void {
    if (this.ocupado() || !this.fecha || this.fecha > this.hoy) return;
    const fecha = this.fecha;
    this.ocupado.set(true);
    this.error.set('');
    this.fechaConsultada.set('');
    this.sesiones.set([]);
    this.maestro.set(null);
    this.clase.set(null);

    this.http.get<Sesion[]>('/api/consultas-academicas/sesiones', { params: { fecha } })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.ocupado.set(false)))
      .subscribe({
        next: sesiones => {
          this.sesiones.set(sesiones);
          this.fechaConsultada.set(fecha.split('-').reverse().join('/'));
        },
        error: (error: HttpErrorResponse) => this.error.set(
          error.error?.message ?? 'No se pudieron consultar las sesiones de clase.'
        )
      });
  }
}