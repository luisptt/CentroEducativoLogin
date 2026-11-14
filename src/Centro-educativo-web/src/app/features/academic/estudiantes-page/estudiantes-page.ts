import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';

interface Grupo {
  grupoId: number;
  anio: number;
  cicloActivo: boolean;
  grado: string;
  seccion: string;
  fechaInicio: string;
  fechaFin: string;
}

interface Parentesco {
  tipoParentescoId: number;
  nombre: string;
}

interface Encargado {
  encargadoId: number;
  nombres: string;
  apellidos: string;
  telefono: string;
  direccion: string | null;
  activo: boolean;
}

interface Estudiante {
  estudianteId: number;
  nombres: string;
  apellidos: string;
  activo: boolean;
  matriculas?: {
    inscripcionEstudianteId: number;
    anio: number;
    grado: string;
    seccion: string;
    fechaInscripcion: string;
    estado: string;
  }[];
  encargados?: {
    estudianteEncargadoId: number;
    encargado: string;
    parentesco: string;
    esPrincipal: boolean;
    vigenteDesde: string;
    vigenteHasta: string | null;
  }[];
}

@Component({
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './estudiantes-page.html',
  styleUrl: './estudiantes-page.scss'
})
export class EstudiantesPage implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly api = '/api/estudiantes';

  readonly hoy = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'America/Guatemala'
  }).format(new Date());

  readonly grupos = signal<Grupo[]>([]);
  readonly parentescos = signal<Parentesco[]>([]);
  readonly estudiante = signal<Estudiante | null>(null);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly mensaje = signal('');

  cui = '';
  nombres = '';
  apellidos = '';
  fechaNacimiento = '';
  codigoMineduc = '';
  grupoId: number | null = null;
  fechaInscripcion = '';

  cuiEncargado = '';
  readonly encargado = signal<Encargado | null>(null);
  readonly altaEncargado = signal(false);
  nombresEncargado = '';
  apellidosEncargado = '';
  telefono = '';
  direccion = '';
  tipoParentescoId: number | null = null;
  esPrincipal = false;
  vigenteDesde = this.hoy;

  ngOnInit(): void {
    this.ejecutar(
      this.http.get<{ grupos?: Grupo[]; parentescos?: Parentesco[] }>(`${this.api}/catalogos`),
      catalogos => {
        this.grupos.set(catalogos.grupos ?? []);
        this.parentescos.set(catalogos.parentescos ?? []);
        const cui = this.route.snapshot.queryParamMap.get('cui');
        if (cui && this.cuiValido(cui)) {
          this.cambiarCui(cui);
          this.buscar();
        }
      }
    );
  }

  fechaVisible(iso: string | null): string {
    return iso ? iso.split('-').reverse().join('/') : 'dd/mm/yyyy';
  }

  grupoSeleccionado(): Grupo | undefined {
    return this.grupos().find(grupo => grupo.grupoId === this.grupoId);
  }

  cambiarGrupo(id: number | null): void {
    this.grupoId = id;
    const grupo = this.grupoSeleccionado();
    this.fechaInscripcion = grupo && this.hoy >= grupo.fechaInicio && this.hoy <= grupo.fechaFin
      ? this.hoy
      : '';
  }

  cambiarCui(cui: string): void {
    this.cui = cui;
    this.estudiante.set(null);
    this.nombres = '';
    this.apellidos = '';
    this.fechaNacimiento = '';
    this.codigoMineduc = '';
    this.limpiarEncargado();
    this.error.set('');
    this.mensaje.set('');
  }

  buscar(): void {
    if (this.ocupado() || !this.cuiValido(this.cui)) return;
    this.mensaje.set('');
    this.estudiante.set(null);
    this.limpiarEncargado();
    this.cargarEstudiante(this.cui, true);
  }

  matricular(): void {
    const grupo = this.grupoSeleccionado();
    if (this.ocupado() || !grupo || !this.cuiValido(this.cui) || !this.nombres.trim()
        || !this.apellidos.trim() || !this.fechaInscripcion || this.estudiante()?.activo === false
        || this.fechaInscripcion < grupo.fechaInicio || this.fechaInscripcion > grupo.fechaFin) return;

    const cui = this.cui;
    this.mensaje.set('');
    this.ejecutar(this.http.post(`${this.api}/matricular`, {
      grupoId: grupo.grupoId,
      fechaInscripcion: this.fechaInscripcion,
      cui,
      nombres: this.nombres.trim(),
      apellidos: this.apellidos.trim(),
      fechaNacimiento: this.fechaNacimiento || null,
      codigoMineduc: this.codigoMineduc.trim() || null
    }), () => {
      this.mensaje.set('Matrícula guardada.');
      this.cargarEstudiante(cui);
    });
  }

  cambiarCuiEncargado(cui: string): void {
    this.limpiarEncargado();
    this.cuiEncargado = cui;
    this.error.set('');
    this.mensaje.set('');
  }

  buscarEncargado(): void {
    const cui = this.cuiEncargado;
    if (this.ocupado() || !this.estudiante()?.activo || !this.cuiValido(cui)) return;

    this.cambiarCuiEncargado(cui);
    this.ejecutar(
      this.http.get<Encargado>(`${this.api}/encargados/por-cui`, { params: { cui } }),
      encargado => {
        this.encargado.set(encargado);
        this.nombresEncargado = encargado.nombres;
        this.apellidosEncargado = encargado.apellidos;
        this.telefono = encargado.telefono;
        this.direccion = encargado.direccion ?? '';
      },
      () => this.altaEncargado.set(true)
    );
  }

  puedeVincular(): boolean {
    return this.cuiValido(this.cuiEncargado)
      && (this.altaEncargado() || this.encargado()?.activo === true)
      && !!this.nombresEncargado.trim()
      && !!this.apellidosEncargado.trim()
      && this.telefono.trim().length >= 8
      && !!this.tipoParentescoId
      && !!this.vigenteDesde
      && this.vigenteDesde <= this.hoy;
  }

  vincular(): void {
    const alumno = this.estudiante();
    if (this.ocupado() || !alumno?.activo || !this.puedeVincular()) return;

    const cui = this.cui;
    this.mensaje.set('');
    this.ejecutar(this.http.post(`${this.api}/${alumno.estudianteId}/encargados`, {
      cui: this.cuiEncargado,
      nombres: this.nombresEncargado.trim(),
      apellidos: this.apellidosEncargado.trim(),
      telefono: this.telefono.trim(),
      direccion: this.direccion.trim() || null,
      tipoParentescoId: this.tipoParentescoId,
      esPrincipal: this.esPrincipal,
      vigenteDesde: this.vigenteDesde
    }), () => {
      this.limpiarEncargado();
      this.mensaje.set('Encargado vinculado.');
      this.cargarEstudiante(cui);
    });
  }

  cuiValido(cui: string): boolean {
    return /^[0-9]{13}$/.test(cui);
  }

  private cargarEstudiante(cui: string, permitirAlta = false): void {
    this.ejecutar(
      this.http.get<Estudiante>(`${this.api}/por-cui`, { params: { cui } }),
      alumno => {
        this.estudiante.set(alumno);
        this.nombres = alumno.nombres;
        this.apellidos = alumno.apellidos;
        this.fechaNacimiento = '';
        this.codigoMineduc = '';
      },
      permitirAlta
        ? () => this.mensaje.set('No se encontró un estudiante con ese CUI. Puedes completar el alta y la matrícula.')
        : undefined
    );
  }

  private limpiarEncargado(): void {
    this.cuiEncargado = '';
    this.encargado.set(null);
    this.altaEncargado.set(false);
    this.nombresEncargado = '';
    this.apellidosEncargado = '';
    this.telefono = '';
    this.direccion = '';
    this.tipoParentescoId = null;
    this.esPrincipal = false;
    this.vigenteDesde = this.hoy;
  }

  private ejecutar<T>(
    solicitud: Observable<T>, completar: (dato: T) => void, alNoEncontrar?: () => void
  ): void {
    this.ocupado.set(true);
    this.error.set('');
    solicitud.pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: dato => {
        this.ocupado.set(false);
        completar(dato);
      },
      error: (error: HttpErrorResponse) => {
        this.ocupado.set(false);
        if (alNoEncontrar && error.status === 404) {
          alNoEncontrar();
          return;
        }
        this.error.set(error.error?.message ?? `No se pudo completar la operación (HTTP ${error.status}).`);
      }
    });
  }
}