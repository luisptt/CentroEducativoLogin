import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type EstadoAsistencia =
  | 'PRESENTE'
  | 'AUSENTE'
  | 'TARDANZA'
  | 'AUSENCIA_JUSTIFICADA';

export interface SolicitudPendiente {
  solicitudId: number;
  gradoSeccionCicloId: number;
  fechaAsistencia: string;
  grado: string;
  seccion: string;
  maestro: string;
  motivo: string;
  solicitadoEnUtc: string;
  totalDetalles: number;
}

export interface DetalleEstudianteSolicitud {
  inscripcionEstudianteId: number;
  nombreCompleto: string;
  codigoMineduc: string | null;
  estado: EstadoAsistencia;
  observacion: string | null;
}

export interface DetalleSolicitudPendiente {
  solicitud: SolicitudPendiente;
  detalle: DetalleEstudianteSolicitud[];
}

export interface RespuestaAprobacion {
  request?: {
    solicitudRegistroAsistenciaRetroactivaId?: number;
    estadoSolicitud?: string;
    cantidadAsistenciasOficiales?: number;
    correlationId?: string;
  };
}

@Injectable({
  providedIn: 'root'
})
export class AttendanceRequestsApiService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl =
    '/api/attendance/retroactive-requests';

  obtenerPendientes(): Observable<SolicitudPendiente[]> {
    return this.http.get<SolicitudPendiente[]>(
      `${this.baseUrl}/pending`
    );
  }

  obtenerDetalle(
    solicitudId: number
  ): Observable<DetalleSolicitudPendiente> {

    return this.http.get<DetalleSolicitudPendiente>(
      `${this.baseUrl}/${solicitudId}/detail`
    );
  }

  aprobar(
    solicitudId: number,
    comentarioResolucion: string
  ): Observable<RespuestaAprobacion> {

    return this.http.put<RespuestaAprobacion>(
      `${this.baseUrl}/${solicitudId}/approve`,
      {
        comentarioResolucion
      }
    );
  }
}