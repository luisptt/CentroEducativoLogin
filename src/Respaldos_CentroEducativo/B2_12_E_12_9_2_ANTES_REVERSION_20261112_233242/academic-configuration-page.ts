import {
  Component,
  inject,
  OnInit,
  signal
} from '@angular/core';

import {
  finalize
} from 'rxjs';

import {
  AcademicApiService
} from '../../../core/academic/academic-api.service';

import {
  AcademicCourse,
  AcademicCycle,
  AcademicGroup,
  AcademicSchedule,
  AcademicScheduleEntry,
  AcademicTeacher
} from '../../../core/academic/academic.models';

import {
  ApiError,
  mapApiError
} from '../../../core/http/api-error';

@Component({
  selector:
    'app-academic-configuration-page',
  imports: [],
  templateUrl:
    './academic-configuration-page.html',
  styleUrl:
    './academic-configuration-page.scss'
})
export class AcademicConfigurationPage
  implements OnInit {

  private readonly academicApi =
    inject(AcademicApiService);

  readonly selectedAcademicView =
    signal<'courses' | 'schedule'>('courses');

  readonly canCreateCycle = signal(false);
  readonly showCreateCycle = signal(false);
  readonly creatingCycle = signal(false);

  readonly newCycleYear =
    signal(String(new Date().getFullYear() + 1));

  readonly newCycleStart = signal('');
  readonly newCycleEnd = signal('');

  readonly cycleCreationError =
    signal<string | null>(null);

  readonly cycleCreationSuccess =
    signal<string | null>(null);
  readonly cycles =
    signal<readonly AcademicCycle[]>([]);

  readonly groups =
    signal<readonly AcademicGroup[]>([]);

  readonly courses =
    signal<readonly AcademicCourse[]>([]);

  readonly teachers =
    signal<readonly AcademicTeacher[]>([]);

  readonly schedule =
    signal<AcademicSchedule | null>(null);

  readonly loadingSchedule =
    signal(false);

  readonly scheduleError =
    signal<string | null>(null);

    readonly publicationDate =
    signal('');

  readonly publishingSchedule =
    signal(false);

  readonly publicationError =
    signal<string | null>(null);

  readonly publicationSuccess =
    signal<string | null>(null);

  readonly weekdays = [
    {
      id: 1,
      name: 'Lunes'
    },
    {
      id: 2,
      name: 'Martes'
    },
    {
      id: 3,
      name: 'Miércoles'
    },
    {
      id: 4,
      name: 'Jueves'
    },
    {
      id: 5,
      name: 'Viernes'
    }
  ] as const;

  readonly selectedCycle =
    signal<AcademicCycle | null>(null);

  readonly selectedGroup =
    signal<AcademicGroup | null>(null);

  readonly selectedTeacherIds =
    signal<Record<number, number>>({});

  readonly assignmentDate =
    signal('');

  readonly loadingCycles =
    signal(false);

  readonly loadingGroups =
    signal(false);

  readonly loadingCourses =
    signal(false);

  readonly loadingTeachers =
    signal(false);

  readonly assigningOfferId =
    signal<number | null>(null);

  readonly error =
    signal<ApiError | null>(null);

  readonly actionError =
    signal<string | null>(null);

  readonly actionSuccess =
    signal<string | null>(null);

  ngOnInit(): void {
    this.checkCycleCreationPermission();
    this.loadTeachers();
    this.loadCycles();
  }

  selectCycle(
    cycle: AcademicCycle
  ): void {
    if (
      this.selectedCycle()
        ?.cicloEscolarId ===
      cycle.cicloEscolarId
    ) {
      return;
    }

    this.selectedCycle.set(cycle);

    this.selectedGroup.set(null);

    this.groups.set([]);
    this.courses.set([]);

    this.schedule.set(null);
    this.scheduleError.set(null);

    this.selectedTeacherIds.set({});

    this.assignmentDate.set(
      cycle.fechaInicio
    );

        this.publicationDate.set(
      cycle.fechaInicio
    );

    this.publicationError.set(null);
    this.publicationSuccess.set(null);

    this.actionError.set(null);
    this.actionSuccess.set(null);

    this.loadGroups(
      cycle.cicloEscolarId
    );
  }

  selectGroup(
    group: AcademicGroup
  ): void {
    this.selectedGroup.set(group);

    this.actionError.set(null);
    this.actionSuccess.set(null);

    this.schedule.set(null);
    this.scheduleError.set(null);

    this.publicationError.set(null);
    this.publicationSuccess.set(null);

    const cycle =
      this.selectedCycle();

    if (cycle) {
      this.publicationDate.set(
        cycle.fechaInicio
      );
    }

    this.loadCourses(
      group.gradoSeccionCicloId
    );

    this.loadSchedule(
      group.gradoSeccionCicloId
    );
  }

  selectAcademicView(
    view: 'courses' | 'schedule'
  ): void {
    this.selectedAcademicView.set(view);
  }

  setAssignmentDate(
    event: Event
  ): void {
    const input =
      event.target as HTMLInputElement;

    this.assignmentDate.set(
      input.value
    );

    this.actionError.set(null);
    this.actionSuccess.set(null);
  }

    setPublicationDate(
    event: Event
  ): void {
    const input =
      event.target as HTMLInputElement;

    this.publicationDate.set(
      input.value
    );

    this.publicationError.set(null);
    this.publicationSuccess.set(null);
  }

  setSelectedTeacher(
    ofertaCursoId: number,
    event: Event
  ): void {
    const select =
      event.target as HTMLSelectElement;

    const docenteId =
      Number(select.value);

    this.selectedTeacherIds.update(
      current => ({
        ...current,
        [ofertaCursoId]:
          Number.isFinite(docenteId)
            ? docenteId
            : 0
      })
    );

    this.actionError.set(null);
    this.actionSuccess.set(null);
  }

  selectedTeacherId(
    ofertaCursoId: number
  ): number {
    return (
      this.selectedTeacherIds()[
        ofertaCursoId
      ] ?? 0
    );
  }

  scheduleEntries(
    diaSemana: number,
    bloqueHorarioId: number
  ): readonly AcademicScheduleEntry[] {
    const currentSchedule =
      this.schedule();

    if (!currentSchedule) {
      return [];
    }

    return currentSchedule.entries.filter(
      entry =>
        entry.diaSemana === diaSemana
        && entry.bloqueHorarioId ===
          bloqueHorarioId
    );
  }

    canPublishSchedule(): boolean {
    const currentSchedule =
      this.schedule();

    return (
      currentSchedule !== null
      && currentSchedule.header.estado ===
        'BORRADOR'
      && this.publicationDate().length > 0
      && !this.publishingSchedule()
    );
  }

  publishSchedule(): void {
    const currentSchedule =
      this.schedule();

    if (!currentSchedule) {
      return;
    }

    const vigenteDesde =
      this.publicationDate();

    if (
      currentSchedule.header.estado !==
        'BORRADOR'
      || vigenteDesde.length === 0
    ) {
      this.publicationError.set(
        'Selecciona una fecha válida para ' +
        'publicar el horario.'
      );

      return;
    }

    this.publishingSchedule.set(true);

    this.publicationError.set(null);
    this.publicationSuccess.set(null);

    this.academicApi
      .publishSchedule(
        currentSchedule
          .header
          .horarioAcademicoId,
        {
          vigenteDesde
        }
      )
      .pipe(
        finalize(
          () =>
            this.publishingSchedule.set(
              false
            )
        )
      )
      .subscribe({
        next: response => {
          this.publicationSuccess.set(
            response.changed
              ? 'El horario fue publicado ' +
                'correctamente.'
              : 'El horario ya se encontraba ' +
                'publicado.'
          );

          const group =
            this.selectedGroup();

          if (group) {
            this.loadSchedule(
              group.gradoSeccionCicloId
            );
          }
        },

        error: requestError => {
          const mapped =
            mapApiError(requestError);

          this.publicationError.set(
            mapped.status === 409
              ? 'El horario ya no se encuentra ' +
                'en estado BORRADOR.'
              : mapped.status === 400
                ? 'El horario no cumple las ' +
                  'reglas necesarias para ' +
                  'ser publicado.'
                : 'No fue posible publicar ' +
                  'el horario.'
          );
        }
      });
  }

  canAssign(
    course: AcademicCourse
  ): boolean {
    const selectedTeacher =
      this.selectedTeacherId(
        course.ofertaCursoId
      );

    return (
      selectedTeacher > 0
      && this.assignmentDate().length > 0
      && selectedTeacher !==
        course.docenteId
      && this.assigningOfferId() === null
    );
  }

  assignTeacher(
    course: AcademicCourse
  ): void {
    const docenteId =
      this.selectedTeacherId(
        course.ofertaCursoId
      );

    const vigenteDesde =
      this.assignmentDate();

    if (
      docenteId <= 0
      || vigenteDesde.length === 0
    ) {
      this.actionError.set(
        'Selecciona un docente y una fecha.'
      );

      return;
    }

    this.assigningOfferId.set(
      course.ofertaCursoId
    );

    this.actionError.set(null);
    this.actionSuccess.set(null);

    this.academicApi
      .assignTeacher(
        course.ofertaCursoId,
        {
          docenteId,
          vigenteDesde
        }
      )
      .pipe(
        finalize(
          () =>
            this.assigningOfferId.set(
              null
            )
        )
      )
      .subscribe({
        next: response => {
          if (response.changed) {
            this.actionSuccess.set(
              'La asignación docente fue ' +
              'guardada correctamente.'
            );
          }
          else {
            this.actionSuccess.set(
              'La asignación ya se encontraba ' +
              'registrada.'
            );
          }

          const group =
            this.selectedGroup();

          if (group) {
            this.loadCourses(
              group.gradoSeccionCicloId
            );

            this.loadSchedule(
              group.gradoSeccionCicloId
            );
          }
        },

        error: requestError => {
          const mapped =
            mapApiError(requestError);

          this.actionError.set(
            mapped.status === 409
              ? 'La fecha de la nueva ' +
                'asignación debe ser posterior ' +
                'a la asignación vigente.'
              : mapped.status === 400
                ? 'La asignación no cumple ' +
                  'las reglas académicas.'
                : 'No fue posible guardar ' +
                  'la asignación docente.'
          );
        }
      });
  }

  private checkCycleCreationPermission(): void {
    this.academicApi.getCapabilities().subscribe({
      next: capabilities => {
        this.canCreateCycle.set(
          capabilities.canCreateCycles
        );
      },
      error: () => {
        this.canCreateCycle.set(false);
      }
    });
  }

  toggleNewCycle(): void {
    this.showCreateCycle.update(value => !value);
    this.cycleCreationError.set(null);
    this.cycleCreationSuccess.set(null);
  }

  private parseCycleDate(
    value: string,
    expectedYear: number
  ): string | null {

    const match =
      /^(\d{2})\/(\d{2})\/(\d{4})$/
        .exec(value.trim());

    if (!match) {
      return null;
    }

    const day = Number(match[1]);
    const month = Number(match[2]);
    const year = Number(match[3]);

    if (year !== expectedYear) {
      return null;
    }

    const verified = new Date(
      Date.UTC(year, month - 1, day)
    );

    if (
      verified.getUTCFullYear() !== year ||
      verified.getUTCMonth() !== month - 1 ||
      verified.getUTCDate() !== day
    ) {
      return null;
    }

    // Solo se envia ISO a la API.
    // En Angular se mantiene dd/mm/aaaa.

    return `${match[3]}-${match[2]}-${match[1]}`;
  }
  submitNewCycle(event: Event): void {
    event.preventDefault();

    if (this.creatingCycle()) {
      return;
    }

    this.cycleCreationError.set(null);
    this.cycleCreationSuccess.set(null);

    const anio = Number(this.newCycleYear());
    const fechaInicio = this.parseCycleDate(
      this.newCycleStart(),
      anio
    );

    const fechaFin = this.parseCycleDate(
      this.newCycleEnd(),
      anio
    );

    if (
      !Number.isInteger(anio) ||
      anio < 2000 ||
      anio > 2100
    ) {
      this.cycleCreationError.set(
        'El año debe estar entre 2000 y 2100.'
      );
      return;
    }

    if (
      fechaInicio === null ||
      fechaFin === null ||
      fechaFin < fechaInicio
    ) {
      this.cycleCreationError.set(
        'Introduce fechas válidas con formato dd/mm/aaaa, ' +
        'dentro del año escolar y con inicio anterior o igual al fin.'
      );
      return;
    }
    this.creatingCycle.set(true);

    this.academicApi.createCycle({
      anio,
      fechaInicio,
      fechaFin
    })
    .pipe(
      finalize(() => this.creatingCycle.set(false))
    )
    .subscribe({
      next: created => {
        this.cycleCreationSuccess.set(
          `Ciclo escolar ${created.anio} creado correctamente. Está inactivo.`
        );

        this.showCreateCycle.set(false);
        this.loadCycles();
      },
      error: (requestError: { status?: number }) => {
        if (requestError.status === 409) {
          this.cycleCreationError.set(
            'Ya existe un ciclo escolar con este año.'
          );
        } else if (requestError.status === 403) {
          this.cycleCreationError.set(
            'No tienes permisos para crear ciclos escolares.'
          );
        } else if (requestError.status === 400) {
          this.cycleCreationError.set(
            'Revisa el año y las fechas del ciclo escolar.'
          );
        } else {
          this.cycleCreationError.set(
            'No fue posible crear el ciclo escolar.'
          );
        }
      }
    });
  }
  private loadCycles(): void {
    this.loadingCycles.set(true);
    this.error.set(null);

    this.academicApi
      .getCycles()
      .pipe(
        finalize(
          () =>
            this.loadingCycles.set(false)
        )
      )
      .subscribe({
        next: cycles => {
          this.cycles.set(cycles);

          const activeCycle =
            cycles.find(
              cycle => cycle.activo
            );

          if (activeCycle) {
            this.selectCycle(
              activeCycle
            );
          }
        },

        error: requestError => {
          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  private loadTeachers(): void {
    this.loadingTeachers.set(true);

    this.academicApi
      .getTeachers()
      .pipe(
        finalize(
          () =>
            this.loadingTeachers.set(
              false
            )
        )
      )
      .subscribe({
        next: teachers => {
          this.teachers.set(
            teachers
          );
        },

        error: requestError => {
          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  private loadGroups(
    cicloEscolarId: number
  ): void {
    this.loadingGroups.set(true);
    this.error.set(null);

    this.academicApi
      .getGroups(cicloEscolarId)
      .pipe(
        finalize(
          () =>
            this.loadingGroups.set(false)
        )
      )
      .subscribe({
        next: groups => {
          this.groups.set(groups);
        },

        error: requestError => {
          this.groups.set([]);

          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  private loadCourses(
    gradoSeccionCicloId: number
  ): void {
    this.loadingCourses.set(true);
    this.error.set(null);

    this.academicApi
      .getCourses(
        gradoSeccionCicloId
      )
      .pipe(
        finalize(
          () =>
            this.loadingCourses.set(false)
        )
      )
      .subscribe({
        next: courses => {
          this.courses.set(courses);

          const selections:
            Record<number, number> = {};

          for (const course of courses) {
            if (
              course.docenteId !== null
            ) {
              selections[
                course.ofertaCursoId
              ] = course.docenteId;
            }
          }

          this.selectedTeacherIds.set(
            selections
          );
        },

        error: requestError => {
          this.courses.set([]);

          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  private loadSchedule(
    gradoSeccionCicloId: number
  ): void {
    this.loadingSchedule.set(true);
    this.scheduleError.set(null);

    this.academicApi
      .getSchedule(
        gradoSeccionCicloId
      )
      .pipe(
        finalize(
          () =>
            this.loadingSchedule.set(
              false
            )
        )
      )
      .subscribe({
        next: schedule => {
          this.schedule.set(schedule);
        },

        error: requestError => {
          this.schedule.set(null);

          const mapped =
            mapApiError(requestError);

          this.scheduleError.set(
            mapped.status === 404
              ? 'Este grupo no tiene un horario registrado.'
              : 'No fue posible consultar el horario académico.'
          );
        }
      });
  }
}