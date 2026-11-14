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

interface ScheduleDraftResponse {
  readonly horarioAcademicoId: number;
  readonly gradoSeccionCicloId: number;
  readonly versionNumero: number;
  readonly plantillaHorarioId: number;
  readonly estado: string;
}

@Component({
  selector: 'app-academic-schedule-draft',
  standalone: true,
  templateUrl: './academic-schedule-draft.html',
  styleUrl: './academic-schedule-draft.scss'
})
export class AcademicScheduleDraftComponent implements OnChanges {
  @Input({ required: true }) groupId = 0;
  @Input() templateId = 1;
  @Input() hasSchedule = false;
  @Input() loadingSchedule = false;

  @Output() readonly draftCreated = new EventEmitter<void>();

  private readonly http = inject(HttpClient);

  readonly creating = signal(false);
  readonly createdDraft = signal<ScheduleDraftResponse | null>(null);
  readonly error = signal<string | null>(null);

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['groupId'] || changes['templateId']) {
      this.createdDraft.set(null);
      this.error.set(null);
    }
  }

  createDraft(event: Event): void {
    event.preventDefault();

    if (
      this.creating() ||
      this.loadingSchedule ||
      this.hasSchedule ||
      this.groupId <= 0
    ) {
      return;
    }

    const requestedGroup = this.groupId;

    this.creating.set(true);
    this.error.set(null);
    this.createdDraft.set(null);

    this.http.post<ScheduleDraftResponse>(
      `/api/academic/schedule-drafts/groups/${requestedGroup}`,
      { plantillaHorarioId: this.templateId }
    )
    .pipe(finalize(() => this.creating.set(false)))
    .subscribe({
      next: result => {
        if (requestedGroup !== this.groupId) {
          return;
        }

        this.createdDraft.set(result);
        this.draftCreated.emit();
      },
      error: (err: HttpErrorResponse) => {
        if (requestedGroup !== this.groupId) {
          return;
        }

        switch (err.status) {
          case 400:
            this.error.set(
              'La clase o la plantilla no cumplen las validaciones.'
            );
            break;

          case 401:
            this.error.set(
              'La sesión expiró. Inicia sesión nuevamente.'
            );
            break;

          case 403:
            this.error.set(
              'No tienes autorización para crear borradores.'
            );
            break;

          case 404:
            this.error.set(
              'La clase seleccionada no existe o no está disponible.'
            );
            break;

          case 409:
            this.error.set(
              'Ya existe un borrador incompatible o hubo un conflicto.'
            );
            break;

          default:
            this.error.set(
              'No fue posible crear el borrador. ' +
              'Revisa la respuesta de la API.'
            );
        }
      }
    });
  }
}