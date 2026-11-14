export interface AcademicGradeOption {
  readonly gradoId: number;
  readonly nivelEducativo: string;
  readonly codigo: string;
  readonly nombre: string;
}

export interface AcademicSectionOption {
  readonly seccionId: number;
  readonly codigo: string;
  readonly nombre: string;
}

export interface AcademicGroupCatalogs {
  readonly grades: readonly AcademicGradeOption[];
  readonly sections: readonly AcademicSectionOption[];
}

export interface CreateAcademicGroupRequest {
  readonly cicloEscolarId: number;
  readonly gradoId: number;
  readonly seccionId: number;
  readonly cupo: number | null;
}
export interface AcademicCycle {
  readonly cicloEscolarId: number;
  readonly anio: number;
  readonly fechaInicio: string;
  readonly fechaFin: string;
  readonly activo: boolean;
}

export interface AcademicGroup {
  readonly gradoSeccionCicloId: number;
  readonly cicloEscolarId: number;
  readonly gradoId: number;
  readonly gradoCodigo: string;
  readonly gradoNombre: string;
  readonly seccionId: number;
  readonly seccionCodigo: string;
  readonly seccionNombre: string;
  readonly cupo: number | null;
  readonly activo: boolean;
  readonly inscritosActivos: number;
}

export interface AcademicCourse {
  readonly ofertaCursoId: number;
  readonly cursoId: number;
  readonly codigo: string;
  readonly nombre: string;
  readonly periodosSemanalesEsperados: number;
  readonly activo: boolean;
  readonly asignacionDocenteCursoId: number | null;
  readonly docenteId: number | null;
  readonly docenteNombre: string | null;
}

export interface AcademicTeacher {
  readonly docenteId: number;
  readonly codigoPersonal: string;
  readonly userName: string;
  readonly nombreCompleto: string;
  readonly especialidad: string | null;
  readonly activo: boolean;
}

export interface AssignTeacherRequest {
  readonly docenteId: number;
  readonly vigenteDesde: string;
}

export interface AcademicTeacherAssignment {
  readonly asignacionDocenteCursoId: number;
  readonly ofertaCursoId: number;
  readonly docenteId: number;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
  readonly asignadoPorUsuarioId: string;
  readonly asignadoEnUtc: string;
}

export interface AssignTeacherResponse {
  readonly changed: boolean;
  readonly assignment:
    AcademicTeacherAssignment;
}

export interface AcademicScheduleHeader {
  readonly horarioAcademicoId: number;
  readonly gradoSeccionCicloId: number;
  readonly versionNumero: number;
  readonly estado: string;
  readonly plantillaHorarioId: number;
  readonly plantillaCodigo: string;
  readonly plantillaNombre: string;
}

export interface AcademicScheduleBlock {
  readonly bloqueHorarioId: number;
  readonly orden: number;
  readonly horaInicio: string;
  readonly horaFin: string;
  readonly tipo: 'CLASE' | 'RECESO';
  readonly nombre: string;
}

export interface AcademicScheduleEntry {
  readonly horarioCursoId: number;
  readonly diaSemana: number;
  readonly bloqueHorarioId: number;
  readonly ofertaCursoId: number;
  readonly cursoCodigo: string;
  readonly cursoNombre: string;
  readonly grupoHorarioId: number;
  readonly grupoCodigo: string;
  readonly grupoNombre: string;
  readonly esGrupoCompleto: boolean;
  readonly docenteId: number | null;
  readonly docenteNombre: string | null;
}

export interface AcademicSchedule {
  readonly header: AcademicScheduleHeader;
  readonly blocks: readonly AcademicScheduleBlock[];
  readonly entries: readonly AcademicScheduleEntry[];
}

export interface PublishScheduleRequest {
  readonly vigenteDesde: string;
}

export interface PublishedSchedule {
  readonly horarioAcademicoId: number;
  readonly gradoSeccionCicloId: number;
  readonly versionNumero: number;
  readonly estado: string;
  readonly vigenteDesde: string;
  readonly vigenteHasta: string | null;
}

export interface PublishScheduleResponse {
  readonly changed: boolean;
  readonly schedule: PublishedSchedule;
}
export interface CreateAcademicCycleRequest {
  readonly anio: number;
  readonly fechaInicio: string;
  readonly fechaFin: string;
}

export interface AcademicCapabilities {
  readonly canCreateCycles: boolean;
  readonly canPublishSchedules: boolean;
}