import { ExpedientePdf } from './expediente-pdf/expediente-pdf';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { finalize, Observable } from 'rxjs';
import { SessionApiService } from '../../../core/session/session-api.service';

interface Grupo {
  grupoId: number;
  anio: number;
  grado: string;
  seccion: string;
  cicloActivo: boolean;
}

interface Alumno {
  estudianteId: number;
  nombres: string;
  apellidos: string;
  estado: string;
}

interface Ficha {
  estudianteId: number;
  nombres: string;
  apellidos: string;
  activo: boolean;
  cui: string;
  fechaNacimiento?: string;
  codigoMineduc?: string;
  matriculas: { inscripcionEstudianteId: number; anio: number; grado: string;
    seccion: string; fechaInscripcion: string; estado: string }[];
  encargados: { estudianteEncargadoId: number; encargado: string; parentesco: string;
    esPrincipal: boolean; telefono?: string; direccion?: string;
    vigenteDesde: string; vigenteHasta: string | null }[];
}

@Component({
  imports: [RouterLink, ExpedientePdf],
  templateUrl: './alumnos-por-grado-page.html',
  styleUrl: './alumnos-por-grado-page.scss'
})
export class AlumnosPorGradoPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly session = inject(SessionApiService);
  private readonly api = '/api/alumnos-por-grado';

  readonly grupos = signal<Grupo[]>([]);
  readonly alumnos = signal<Alumno[]>([]);
  readonly ficha = signal<Ficha | null>(null);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly consultado = signal(false);
  readonly secretaria = signal(false);

  ngOnInit(): void {
    this.leer(this.http.get<Grupo[]>(`${this.api}/grupos`), grupos => this.grupos.set(grupos));
    this.session.getCurrentSession().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: sesion => this.secretaria.set(sesion.roles.includes('Secretaria')),
      error: () => this.secretaria.set(false)
    });
  }

  cargarGrupo(valor: string): void {
    if (this.ocupado()) return;
    this.ficha.set(null);
    this.alumnos.set([]);
    this.consultado.set(false);
    this.error.set('');
    if (!valor) return;

    this.leer(this.http.get<Alumno[]>(`${this.api}/grupos/${valor}/alumnos`), alumnos => {
      this.alumnos.set(alumnos);
      this.consultado.set(true);
    });
  }

  abrirFicha(id: number): void {
    if (this.ocupado()) return;
    this.ficha.set(null);
    this.leer(this.http.get<Ficha>(`${this.api}/alumnos/${id}`), ficha => this.ficha.set(ficha));
  }

  fecha(iso?: string | null): string {
    return iso ? iso.slice(0, 10).split('-').reverse().join('/') : '—';
  }

  private leer<T>(peticion: Observable<T>, completar: (dato: T) => void): void {
    this.error.set('');
    this.ocupado.set(true);
    peticion.pipe(
      takeUntilDestroyed(this.destroyRef),
      finalize(() => this.ocupado.set(false))
    ).subscribe({
      next: completar,
      error: (error: HttpErrorResponse) => this.error.set(
        error.error?.message ?? `No se pudo completar la consulta (HTTP ${error.status}).`
      )
    });
  }
}