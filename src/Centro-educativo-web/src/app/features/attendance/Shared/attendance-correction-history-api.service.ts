import {
  Injectable,
  inject
} from '@angular/core';

import {
  HttpClient,
  HttpParams
} from '@angular/common/http';

import {
  Observable
} from 'rxjs';

import {
  AttendanceCorrectionHistoryFilter,
  AttendanceCorrectionHistoryItem
} from './attendance-correction-history.models';

@Injectable({
  providedIn: 'root'
})
export class AttendanceCorrectionHistoryApiService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl =
    '/api/attendance/correction-requests';

  getHistory(
    estado: AttendanceCorrectionHistoryFilter = 'TODOS',
    limite = 50
  ): Observable<AttendanceCorrectionHistoryItem[]> {

    let params = new HttpParams()
      .set('limite', String(limite));

    if (estado !== 'TODOS') {
      params = params.set('estado', estado);
    }

    return this.http.get<AttendanceCorrectionHistoryItem[]>(
      `${this.baseUrl}/history`,
      { params }
    );
  }

  getHistoryDetail(
    solicitudId: number
  ): Observable<AttendanceCorrectionHistoryItem> {

    return this.http.get<AttendanceCorrectionHistoryItem>(
      `${this.baseUrl}/history/${solicitudId}`
    );
  }
}
