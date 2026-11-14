import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface AttendanceAssignedGroup {
  gradoSeccionCicloId: number;
  cicloEscolarId: number;
  grado: string;
  seccion: string;
}

export interface AttendanceStudent {
  inscripcionEstudianteId: number;
  nombreCompleto: string;
  codigoMineduc: string | null;
}

export type AttendanceStatus =
  | 'PRESENTE'
  | 'AUSENTE'
  | 'TARDANZA'
  | 'AUSENCIA_JUSTIFICADA';

export interface AttendanceDetail {
  inscripcionEstudianteId: number;
  estado: AttendanceStatus;
  observacion: string | null;
}

export interface CreateRetroactiveAttendanceRequest {
  gradoSeccionCicloId: number;
  fechaAsistencia: string;
  motivo: string;
  detalle: AttendanceDetail[];
}

@Injectable({
  providedIn: 'root'
})
export class AttendanceRegisterApiService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl = '/api/attendance';

  getGroups(
    fecha: string
  ): Observable<AttendanceAssignedGroup[]> {

    return this.http.get<AttendanceAssignedGroup[]>(
      `${this.baseUrl}/my-groups`,
      {
        params: { fecha }
      }
    );
  }

  getStudents(
    grupoId: number,
    fecha: string
  ): Observable<AttendanceStudent[]> {

    return this.http.get<AttendanceStudent[]>(
      `${this.baseUrl}/my-groups/${grupoId}/students`,
      {
        params: { fecha }
      }
    );
  }

  registerDaily(request: CreateRetroactiveAttendanceRequest): Observable<unknown> {
    return this.http.post(`${this.baseUrl}/daily`, {
      grupoId: request.gradoSeccionCicloId,
      fecha: request.fechaAsistencia,
      detalle: request.detalle.map(estudiante => ({
        inscripcionId: estudiante.inscripcionEstudianteId,
        estado: estudiante.estado,
        observacion: estudiante.observacion
      }))
    });
  }

  createRetroactiveRequest(
    request: CreateRetroactiveAttendanceRequest
  ): Observable<unknown> {

    return this.http.post<unknown>(
      `${this.baseUrl}/retroactive-requests`,
      request
    );
  }
}