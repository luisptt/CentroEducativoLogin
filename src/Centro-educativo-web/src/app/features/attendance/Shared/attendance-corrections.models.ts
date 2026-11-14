export type AttendanceCorrectionState =
  | 'PRESENTE'
  | 'AUSENTE'
  | 'TARDANZA'
  | 'AUSENCIA_JUSTIFICADA';


/* ==========================================
   ASISTENCIA OFICIAL DEL MAESTRO
========================================== */

export interface TeacherOfficialAttendanceRecord {

  asistenciaEstudianteId: number;

  inscripcionEstudianteId: number;

  nombreCompleto: string;

  codigoMineduc: string | null;

  estado: AttendanceCorrectionState;

  observacion: string | null;
}


/* ==========================================
   CREAR SOLICITUD DE CORRECCION
========================================== */

export interface CreateAttendanceCorrectionRequest {

  fecha: string;

  asistenciaEstudianteId: number;

  estadoSolicitado: AttendanceCorrectionState;

  observacionSolicitada: string | null;

  motivo: string;
}


export interface CreateAttendanceCorrectionResponse {

  request: {

    solicitudCorreccionAsistenciaEstudianteId: number;

    asistenciaEstudianteId: number;

    fecha: string;

    estadoActual: string;

    estadoSolicitado: string;

    estadoSolicitud: string;

    correlationId: string;
  };
}


/* ==========================================
   SOLICITUDES PENDIENTES DE SECRETARIA
========================================== */

export interface SecretaryAttendanceCorrection {

  solicitudId: number;

  asistenciaEstudianteId: number;

  fecha: string;

  estadoActual: string;

  observacionActual: string | null;

  estadoSolicitado: string;

  observacionSolicitada: string | null;

  motivo: string;

  estadoSolicitud: string;

  solicitadoEnUtc: string;

  maestro: string;

  estudiante: string;

  codigoMineduc: string | null;

  gradoSeccionCicloId: number | null;

  grado: string | null;

  seccion: string | null;

  estadoOficialVigente: string | null;

  observacionOficialVigente: string | null;
}


/* ==========================================
   RESPUESTA DE APROBACION
========================================== */

export interface ApproveAttendanceCorrectionResponse {

  request: {

    solicitudCorreccionAsistenciaEstudianteId: number;

    correccionAsistenciaEstudianteId: number;

    asistenciaEstudianteId: number;

    fecha: string;

    estadoAnterior: string;

    estadoNuevo: string;

    estadoSolicitud: string;

    correlationId: string;
  };
}

/* ==========================================
   RESPUESTA DE RECHAZO
========================================== */

export interface RejectAttendanceCorrectionResponse {

  request: {

    solicitudCorreccionAsistenciaEstudianteId: number;

    asistenciaEstudianteId: number;

    fecha: string;

    estadoSolicitud: 'RECHAZADA';

    resueltoPorUsuarioId: string;

    resueltoEnUtc: string;

    comentarioResolucion: string;

    correlationId: string;
  };
}
