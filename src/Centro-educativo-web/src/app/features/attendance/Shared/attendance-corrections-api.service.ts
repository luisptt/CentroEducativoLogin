import {
  HttpClient
} from '@angular/common/http';

import {
  inject,
  Injectable
} from '@angular/core';

import {
  Observable
} from 'rxjs';

import {
  TeacherOfficialAttendanceRecord,
  CreateAttendanceCorrectionRequest,
  CreateAttendanceCorrectionResponse,
  SecretaryAttendanceCorrection,
  ApproveAttendanceCorrectionResponse,
  RejectAttendanceCorrectionResponse
} from './attendance-corrections.models';


@Injectable({
  providedIn: 'root'
})
export class AttendanceCorrectionsApiService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl = '/api/attendance';


  /* ==========================================
     MAESTRO: CONSULTAR ASISTENCIA OFICIAL
  ========================================== */

  getOfficialAttendance(
    grupoId: number,
    fecha: string
  ): Observable<TeacherOfficialAttendanceRecord[]> {

    return this.http.get<TeacherOfficialAttendanceRecord[]>(
      `${this.baseUrl}/my-groups/${grupoId}/official-attendance`,
      {
        params: {
          fecha
        }
      }
    );
  }


  /* ==========================================
     MAESTRO: CREAR SOLICITUD
  ========================================== */

  createCorrectionRequest(
    request: CreateAttendanceCorrectionRequest
  ): Observable<CreateAttendanceCorrectionResponse> {

    return this.http.post<CreateAttendanceCorrectionResponse>(
      `${this.baseUrl}/correction-requests`,
      request
    );
  }


  /* ==========================================
     SECRETARIA: CONSULTAR PENDIENTES
  ========================================== */

  getPendingCorrections():
    Observable<SecretaryAttendanceCorrection[]> {

    return this.http.get<SecretaryAttendanceCorrection[]>(
      `${this.baseUrl}/correction-requests/pending`
    );
  }


  /* ==========================================
     SECRETARIA: CONSULTAR DETALLE
  ========================================== */

  getCorrectionDetail(
    solicitudId: number
  ): Observable<SecretaryAttendanceCorrection> {

    return this.http.get<SecretaryAttendanceCorrection>(
      `${this.baseUrl}/correction-requests/${solicitudId}/detail`
    );
  }


  /* ==========================================
     SECRETARIA: APROBAR SOLICITUD
  ========================================== */

  approveCorrection(
    solicitudId: number,
    comentarioResolucion: string | null
  ): Observable<ApproveAttendanceCorrectionResponse> {

    return this.http.put<ApproveAttendanceCorrectionResponse>(
      `${this.baseUrl}/correction-requests/${solicitudId}/approve`,
      {
        comentarioResolucion
      }
    );
  }


  /* ==========================================
     SECRETARIA: RECHAZAR SOLICITUD
  ========================================== */

  rejectCorrection(
    solicitudId: number,
    comentarioResolucion: string
  ): Observable<RejectAttendanceCorrectionResponse> {

    return this.http.put<RejectAttendanceCorrectionResponse>(
      `${this.baseUrl}/correction-requests/${solicitudId}/reject`,
      {
        comentarioResolucion
      }
    );
  }
}