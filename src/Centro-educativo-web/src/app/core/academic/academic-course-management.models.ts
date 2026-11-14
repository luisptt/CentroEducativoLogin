export interface AcademicCourseCatalogItem {
  readonly cursoId: number;
  readonly codigo: string;
  readonly nombre: string;
  readonly yaAsignado: boolean;
  readonly ofertaActiva: boolean;
  readonly periodosSemanalesEsperados: number | null;
}

export interface AcademicCourseManagementCatalog {
  readonly gradoSeccionCicloId: number;
  readonly gradoId: number;
  readonly gradoNombre: string;
  readonly cursos: readonly AcademicCourseCatalogItem[];
}

export interface AcademicCourseOfferCreated {
  readonly ofertaCursoId: number;
  readonly gradoSeccionCicloId: number;
  readonly cursoId: number;
  readonly codigo: string;
  readonly nombre: string;
  readonly periodosSemanalesEsperados: number;
  readonly activo: boolean;
}

export interface AssignExistingAcademicCourseRequest {
  readonly cursoId: number;
  readonly periodosSemanalesEsperados: number;
}

export interface CreateAndAssignAcademicCourseRequest {
  readonly codigo: string;
  readonly nombre: string;
  readonly periodosSemanalesEsperados: number;
}