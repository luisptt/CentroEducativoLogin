import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { SessionApiService } from '../../../../core/session/session-api.service';

interface VersionPdf {
  numeroVersion: number;
  nombreArchivo: string;
  motivoCambio: string | null;
  cargadoEnUtc: string;
}

@Component({
  selector: 'app-expediente-pdf',
  imports: [FormsModule],
  templateUrl: './expediente-pdf.html',
  styleUrl: './expediente-pdf.scss'
})
export class ExpedientePdf implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly sesion = inject(SessionApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly formatoFecha = new Intl.DateTimeFormat('es-GT', {
    timeZone: 'America/Guatemala',
    dateStyle: 'short',
    timeStyle: 'short'
  });

  readonly estudianteId = input.required<number>();
  readonly versiones = signal<VersionPdf[] | null>(null);
  readonly puedeEditar = signal(false);
  readonly ocupado = signal(false);
  readonly error = signal('');
  readonly mensaje = signal('');
  readonly archivo = signal<File | null>(null);
  motivo = '';

  private get url(): string {
    return `/api/alumnos-por-grado/alumnos/${this.estudianteId()}/expediente`;
  }

  ngOnInit(): void {
    this.actualizar();
    this.sesion.getCurrentSession().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: sesion => this.puedeEditar.set(
        sesion.roles.includes('Secretaria') || sesion.roles.includes('Director')
      ),
      error: () => this.puedeEditar.set(false)
    });
  }

  actualizar(): void {
    if (this.ocupado()) return;
    this.ejecutar(this.http.get<VersionPdf[]>(this.url), versiones => {
      this.versiones.set(versiones);
    });
  }

  seleccionar(input: HTMLInputElement): void {
    this.archivo.set(input.files?.item(0) ?? null);
  }

  guardar(input: HTMLInputElement): void {
    const versiones = this.versiones();
    const archivo = this.archivo();
    if (this.ocupado() || !this.puedeEditar() || versiones === null || !archivo) return;

    const vigente = versiones[0]?.numeroVersion ?? 0;
    const motivo = this.motivo.trim();
    if (vigente > 0 && !motivo) return;

    this.mensaje.set('');
    const datos = new FormData();
    datos.append('archivo', archivo);
    datos.append('versionEsperada', String(vigente));
    if (motivo) datos.append('motivo', motivo);

    this.ejecutar(
      this.http.post<{ numeroVersion: number }>(this.url, datos),
      resultado => {
        this.limpiarFormulario(input);
        this.versiones.set(null);
        this.mensaje.set(`PDF guardado como versión ${resultado.numeroVersion}.`);
        this.actualizar();
      },
      error => {
        if (error.status !== 409) return false;
        this.limpiarFormulario(input);
        this.versiones.set(null);
        this.mensaje.set('El expediente cambió. Revisa la versión vigente antes de volver a cargar.');
        this.actualizar();
        return true;
      }
    );
  }

  descargar(version: VersionPdf): void {
    if (this.ocupado()) return;
    const url = `${this.url}/versiones/${version.numeroVersion}/pdf`;

    this.ejecutar(this.http.get(url, { responseType: 'blob' }), archivo => {
      const enlace = document.createElement('a');
      const recurso = URL.createObjectURL(archivo);
      enlace.href = recurso;
      enlace.download = version.nombreArchivo;
      document.body.append(enlace);
      enlace.click();
      enlace.remove();
      setTimeout(() => URL.revokeObjectURL(recurso), 1000);
    });
  }

  fecha(utc: string): string {
    return this.formatoFecha.format(new Date(utc));
  }

  private limpiarFormulario(input: HTMLInputElement): void {
    input.value = '';
    this.archivo.set(null);
    this.motivo = '';
  }

  private ejecutar<T>(
    solicitud: Observable<T>,
    completar: (dato: T) => void,
    manejarError?: (error: HttpErrorResponse) => boolean
  ): void {
    this.error.set('');
    this.ocupado.set(true);
    solicitud.pipe(
      takeUntilDestroyed(this.destroyRef)
    ).subscribe({
      next: dato => {
        this.ocupado.set(false);
        completar(dato);
      },
      error: (error: HttpErrorResponse) => {
        this.ocupado.set(false);
        if (manejarError?.(error)) return;
        this.error.set(error.error?.message ?? `No se pudo completar la operación (HTTP ${error.status}).`);
      }
    });
  }
}