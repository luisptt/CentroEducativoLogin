import {
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  signal
} from '@angular/core';

import {
  FormsModule
} from '@angular/forms';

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
  AttendanceCorrectionHistoryApiService
} from '../Shared/attendance-correction-history-api.service';

import {
  AttendanceCorrectionHistoryFilter,
  AttendanceCorrectionHistoryItem
} from '../Shared/attendance-correction-history.models';

@Component({
  selector: 'app-attendance-correction-history-page',
  standalone: true,
  imports: [
    FormsModule
  ],
  templateUrl: './attendance-correction-history-page.html',
  styleUrl: './attendance-correction-history-page.scss'
})
export class AttendanceCorrectionHistoryPage implements OnInit {

  private readonly api =
    inject(AttendanceCorrectionHistoryApiService);

  private readonly destroyRef =
    inject(DestroyRef);

  readonly filtros: {
    valor: AttendanceCorrectionHistoryFilter;
    texto: string;
  }[] = [
    { valor: 'TODOS', texto: 'Todas' },
    { valor: 'PENDIENTE', texto: 'Pendientes' },
    { valor: 'APROBADA', texto: 'Aprobadas' },
    { valor: 'RECHAZADA', texto: 'Rechazadas' }
  ];

  readonly filtro =
    signal<AttendanceCorrectionHistoryFilter>('TODOS');

  readonly registros =
    signal<AttendanceCorrectionHistoryItem[]>([]);

  readonly detalle =
    signal<AttendanceCorrectionHistoryItem | null>(null);

  readonly cargandoLista = signal(false);
  readonly cargandoDetalle = signal(false);

  readonly errorLista = signal<string | null>(null);
  readonly errorDetalle = signal<string | null>(null);

  readonly total =
    computed(() => this.registros().length);

  ngOnInit(): void {
    this.cargarHistorial();
  }

  cambiarFiltro(
    nuevoFiltro: AttendanceCorrectionHistoryFilter
  ): void {
    this.filtro.set(nuevoFiltro);
    this.cerrarDetalle();
    this.cargarHistorial();
  }

  cargarHistorial(): void {

    if (this.cargandoLista()) {
      return;
    }

    this.cargandoLista.set(true);
    this.errorLista.set(null);

    this.api.getHistory(this.filtro(), 100)
      .pipe(
        finalize(() => this.cargandoLista.set(false)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {
          this.registros.set(respuesta);
        },

        error: error => {
          this.registros.set([]);
          this.errorLista.set(this.leerError(error));
        }
      });
  }

  abrirDetalle(
    solicitud: AttendanceCorrectionHistoryItem
  ): void {

    if (this.cargandoDetalle()) {
      return;
    }

    this.detalle.set(null);
    this.errorDetalle.set(null);
    this.cargandoDetalle.set(true);

    this.api.getHistoryDetail(solicitud.solicitudId)
      .pipe(
        finalize(() => this.cargandoDetalle.set(false)),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe({
        next: respuesta => {
          this.detalle.set(respuesta);
        },

        error: error => {
          this.errorDetalle.set(this.leerError(error));
        }
      });
  }

  cerrarDetalle(): void {
    this.detalle.set(null);
    this.errorDetalle.set(null);
  }

  formatearFecha(fecha: string): string {

    const partes = fecha.slice(0, 10).split('-');

    if (partes.length !== 3) {
      return fecha;
    }

    return `${partes[2]}/${partes[1]}/${partes[0]}`;
  }

  formatearFechaHora(fechaUtc: string | null): string {

    if (!fechaUtc) {
      return 'Sin resolver';
    }

    const fecha = new Date(fechaUtc);

    if (Number.isNaN(fecha.getTime())) {
      return 'Fecha no disponible';
    }

    return fecha.toLocaleString('es-GT', {
      timeZone: 'America/Guatemala',
      day: '2-digit',
      month: '2-digit',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false
    });
  }

  private leerError(error: unknown): string {

    if (error instanceof HttpErrorResponse) {

      if (error.status === 401) {
        return 'La sesión no es válida. Inicia sesión nuevamente.';
      }

      if (error.status === 403) {
        return 'No tienes permisos para consultar este historial.';
      }

      if (error.status === 0) {
        return 'No fue posible conectar con la API.';
      }

      if (
        error.error &&
        typeof error.error.message === 'string'
      ) {
        return error.error.message;
      }
    }

    return 'No fue posible completar la consulta.';
  }
}

