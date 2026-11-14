export type AttendanceCorrectionHistoryState =
  | 'PENDIENTE'
  | 'APROBADA'
  | 'RECHAZADA';

export type AttendanceCorrectionHistoryFilter =
  | 'TODOS'
  | AttendanceCorrectionHistoryState;

export interface AttendanceCorrectionHistoryItem {
  solicitudId: number;
  asistenciaEstudianteId: number;
  fecha: string;
  estadoActual: string;
  estadoSolicitado: string;
  estadoSolicitud: AttendanceCorrectionHistoryState;
  observacionActual: string | null;
  observacionSolicitada: string | null;
  motivo: string;
  solicitadoEnUtc: string;
  resueltoEnUtc: string | null;
  comentarioResolucion: string | null;
  maestro: string;
  resueltoPor: string | null;
  estudiante: string;
  codigoMineduc: string | null;
  estadoOficialVigente: string | null;
  observacionOficialVigente: string | null;
}
