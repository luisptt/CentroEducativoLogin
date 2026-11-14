import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import {
  Component,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
  inject,
  signal
} from '@angular/core';
import { finalize } from 'rxjs';

import {
  AcademicCourse,
  AcademicSchedule
} from '../../../../core/academic/academic.models';

interface SlotWriteResponse {
  readonly changed: boolean;
  readonly horarioCursoId: number | null;
}

@Component({
  selector: 'app-academic-schedule-slot-editor',
  standalone: true,
  templateUrl: './academic-schedule-slot-editor.html',
  styleUrl: './academic-schedule-slot-editor.scss'
})
export class AcademicScheduleSlotEditorComponent implements OnChanges {
  @Input({ required: true }) schedule!: AcademicSchedule;
  @Input() courses: readonly AcademicCourse[] = [];
  @Input() canEdit = false;

  @Output() readonly slotSaved = new EventEmitter<void>();

  private readonly http = inject(HttpClient);

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly success = signal<string | null>(null);

  readonly weekdays = [
    { id: 1, name: 'Lunes' },
    { id: 2, name: 'Martes' },
    { id: 3, name: 'Miércoles' },
    { id: 4, name: 'Jueves' },
    { id: 5, name: 'Viernes' }
  ] as const;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['schedule']) {
      const previous = changes['schedule'].previousValue as
        AcademicSchedule | undefined;

      const previousId = previous?.header.horarioAcademicoId;
      const currentId = this.schedule?.header.horarioAcademicoId;

      if (previousId !== currentId) {
        this.error.set(null);
        this.success.set(null);
      }
    }
  }

  hasSubgroups(): boolean {
    return this.schedule.entries.some(
      entry => !entry.esGrupoCompleto
    );
  }

  canModify(): boolean {
    return this.canEdit &&
      this.schedule.header.estado === 'BORRADOR' &&
      !this.hasSubgroups() &&
      !this.saving();
  }

  activeCourses(): readonly AcademicCourse[] {
    return this.courses.filter(course => course.activo);
  }

  currentOffer(day: number, blockId: number): number | null {
    const entry = this.schedule.entries.find(
      item =>
        item.diaSemana === day &&
        item.bloqueHorarioId === blockId &&
        item.esGrupoCompleto
    );

    return entry?.ofertaCursoId ?? null;
  }

  currentOfferValue(day: number, blockId: number): string {
    return String(this.currentOffer(day, blockId) ?? '');
  }

  assignedCount(offerId: number): number {
    return this.schedule.entries.filter(
      entry =>
        entry.ofertaCursoId === offerId &&
        entry.esGrupoCompleto
    ).length;
  }

  onSlotChange(
    event: Event,
    day: number,
    blockId: number
  ): void {
    const select = event.target as HTMLSelectElement;
    const previous = this.currentOffer(day, blockId);
    const value = select.value;
    const offerId = value === '' ? null : Number(value);

    if (!this.canModify()) {
      select.value = String(previous ?? '');
      return;
    }

    if (offerId === previous) {
      return;
    }

    if (
      offerId !== null &&
      !this.activeCourses().some(
        course => course.ofertaCursoId === offerId
      )
    ) {
      select.value = String(previous ?? '');
      this.error.set('Selecciona un curso válido de esta clase.');
      return;
    }

    const scheduleId = this.schedule.header.horarioAcademicoId;

    const url =
      `/api/academic/schedule-drafts/${scheduleId}/slots`;

    this.saving.set(true);
    this.error.set(null);
    this.success.set(null);

    const request = offerId === null
      ? this.http.delete<SlotWriteResponse>(url, {
          params: {
            diaSemana: String(day),
            bloqueHorarioId: String(blockId)
          }
        })
      : this.http.put<SlotWriteResponse>(url, {
          diaSemana: day,
          bloqueHorarioId: blockId,
          ofertaCursoId: offerId
        });

    request
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: result => {
          if (
            this.schedule.header.horarioAcademicoId !== scheduleId
          ) {
            return;
          }

          this.success.set(
            result.changed
              ? 'Período guardado correctamente en el borrador.'
              : 'El período ya tenía esa configuración.'
          );

          this.slotSaved.emit();
        },

        error: (err: HttpErrorResponse) => {
          select.value = String(previous ?? '');

          if (
            this.schedule.header.horarioAcademicoId !== scheduleId
          ) {
            return;
          }

          this.error.set(this.describeError(err));
        }
      });
  }

  private describeError(err: HttpErrorResponse): string {
    if (err.status === 401) {
      return 'La sesión expiró. Inicia sesión nuevamente.';
    }

    if (err.status === 403) {
      return 'No tienes autorización para editar este horario.';
    }

    if (err.status === 404) {
      return 'La oferta académica indicada no está disponible.';
    }

    if (err.status === 409) {
      return typeof err.error?.message === 'string'
        ? err.error.message
        : 'Conflicto de horarios o límite de períodos alcanzado.';
    }

    if (err.status === 400) {
      return typeof err.error?.message === 'string'
        ? err.error.message
        : 'Datos no válidos para este período.';
    }

    return 'No fue posible guardar el período. Revisa la API.';
  }
}