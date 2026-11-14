import {
  Component,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
  computed,
  inject,
  signal
} from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { finalize } from 'rxjs';

import {
  AcademicCourseManagementCatalog
} from '../../../../core/academic/academic-course-management.models';

import {
  AcademicCourseManagementApiService
} from '../../../../core/academic/academic-course-management-api.service';

@Component({
  selector: 'app-academic-course-management',
  standalone: true,
  templateUrl: './academic-course-management.html',
  styleUrl: './academic-course-management.scss'
})
export class AcademicCourseManagementComponent implements OnChanges {
  @Input({ required: true }) groupId = 0;
  @Output() readonly coursesChanged = new EventEmitter<void>();

  private readonly api = inject(AcademicCourseManagementApiService);

  readonly catalog = signal<AcademicCourseManagementCatalog | null>(null);
  readonly loading = signal(false);
  readonly saving = signal(false);

  readonly mode = signal<'existing' | 'new' | null>(null);

  readonly error = signal<string | null>(null);
  readonly success = signal<string | null>(null);

  readonly assignedCount = computed(() =>
    this.catalog()?.cursos.filter(item => item.yaAsignado).length ?? 0
  );

  readonly availableCourses = computed(() =>
    this.catalog()?.cursos.filter(item => !item.yaAsignado) ?? []
  );

  selectedCourseId = '';
  existingPeriods = '';
  newCode = '';
  newName = '';
  newPeriods = '';

  ngOnChanges(changes: SimpleChanges): void {
    if (!changes['groupId']) {
      return;
    }

    this.catalog.set(null);
    this.mode.set(null);
    this.error.set(null);
    this.success.set(null);

    if (this.groupId > 0) {
      this.loadCatalog();
    }
  }

  chooseMode(mode: 'existing' | 'new'): void {
    if (this.saving()) {
      return;
    }

    this.mode.set(this.mode() === mode ? null : mode);
    this.error.set(null);
    this.success.set(null);
  }

  reload(): void {
    if (!this.saving()) {
      this.loadCatalog();
    }
  }

  private loadCatalog(): void {
    const requestedGroup = this.groupId;

    this.loading.set(true);
    this.error.set(null);

    this.api.getCatalog(requestedGroup)
      .pipe(finalize(() => {
        if (this.groupId === requestedGroup) {
          this.loading.set(false);
        }
      }))
      .subscribe({
        next: result => {
          if (this.groupId === requestedGroup) {
            this.catalog.set(result);
          }
        },
        error: err => {
          if (this.groupId === requestedGroup) {
            this.error.set(this.describeError(err));
          }
        }
      });
  }

  saveExisting(event: Event): void {
    event.preventDefault();

    if (this.saving() || this.loading()) {
      return;
    }

    const courseId = Number(this.selectedCourseId);
    const periods = this.parsePeriods(this.existingPeriods);

    const selected = this.catalog()?.cursos.find(item =>
      item.cursoId === courseId && !item.yaAsignado
    );

    if (!selected) {
      this.error.set('Selecciona un curso disponible.');
      return;
    }

    if (periods === null) {
      this.error.set('Los períodos semanales deben estar entre 1 y 40.');
      return;
    }

    const requestedGroup = this.groupId;

    this.saving.set(true);
    this.error.set(null);
    this.success.set(null);

    this.api.assignExisting(requestedGroup, {
      cursoId: selected.cursoId,
      periodosSemanalesEsperados: periods
    })
    .pipe(finalize(() => this.saving.set(false)))
    .subscribe({
      next: () => {
        if (requestedGroup !== this.groupId) {
          return;
        }

        this.success.set(
          `${selected.nombre} se agregó correctamente a esta clase.`
        );

        this.selectedCourseId = '';
        this.existingPeriods = '';
        this.mode.set(null);

        this.loadCatalog();
        this.coursesChanged.emit();
      },
      error: err => {
        if (requestedGroup === this.groupId) {
          this.error.set(this.describeError(err));
        }
      }
    });
  }

  saveNew(event: Event): void {
    event.preventDefault();

    if (this.saving() || this.loading()) {
      return;
    }

    const codigo = this.newCode.trim().toUpperCase();
    const nombre = this.newName.trim();
    const periods = this.parsePeriods(this.newPeriods);

    if (
      codigo.length < 1 ||
      codigo.length > 30 ||
      !/^[A-Z0-9][A-Z0-9._-]*$/.test(codigo)
    ) {
      this.error.set(
        'El código admite de 1 a 30 caracteres: letras, números, ' +
        'puntos, guiones y guiones bajos.'
      );
      return;
    }

    if (nombre.length < 1 || nombre.length > 120) {
      this.error.set(
        'El nombre del curso debe tener entre 1 y 120 caracteres.'
      );
      return;
    }

    if (periods === null) {
      this.error.set('Los períodos semanales deben estar entre 1 y 40.');
      return;
    }

    const requestedGroup = this.groupId;

    this.saving.set(true);
    this.error.set(null);
    this.success.set(null);

    this.api.createAndAssign(requestedGroup, {
      codigo,
      nombre,
      periodosSemanalesEsperados: periods
    })
    .pipe(finalize(() => this.saving.set(false)))
    .subscribe({
      next: () => {
        if (requestedGroup !== this.groupId) {
          return;
        }

        this.success.set(
          `Curso ${nombre} creado y asociado correctamente.`
        );

        this.newCode = '';
        this.newName = '';
        this.newPeriods = '';
        this.mode.set(null);

        this.loadCatalog();
        this.coursesChanged.emit();
      },
      error: err => {
        if (requestedGroup === this.groupId) {
          this.error.set(this.describeError(err));
        }
      }
    });
  }

  private parsePeriods(value: string): number | null {
    const clean = value.trim();

    if (!/^\d+$/.test(clean)) {
      return null;
    }

    const parsed = Number(clean);

    return Number.isInteger(parsed) &&
      parsed >= 1 &&
      parsed <= 40
        ? parsed
        : null;
  }

  private describeError(error: unknown): string {
    const status = error instanceof HttpErrorResponse
      ? error.status
      : 0;

    switch (status) {
      case 400:
        return 'Los datos del curso no cumplen las validaciones.';
      case 401:
        return 'La sesión expiró. Cierra sesión e inicia nuevamente.';
      case 403:
        return 'No tienes autorización para administrar cursos.';
      case 404:
        return 'No se encontró la clase o el curso seleccionado.';
      case 409:
        return 'El curso o su asociación ya existe.';
      default:
        return 'No fue posible completar la operación. ' +
          'Revisa la respuesta de la API.';
    }
  }
}