import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { SessionApiService } from '../../../core/session/session-api.service';

interface StaffRow {
  personalId: number;
  usuario: string;
  docente: boolean;
  estado: string | null;
  horaEntrada: string | null;
  observacion: string | null;
  autorizado: boolean;
  version: string | null;
}

interface FilaPuntualidad {
  usuarioId: string;
  usuario: string;
  cargo: string | null;
  horaEntrada: string | null;
  estado: string | null;
  puntualidad: string;
}

interface EntryResult {
  registro: { Fecha: string; HoraEntrada: string; Estado: string };
}

@Component({
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './attendance-staff-page.html',
  styleUrl: './attendance-staff-page.scss'
})
export class AttendanceStaffPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly url = '/api/attendance/staff';

  readonly roles = signal<string[]>([]);
  readonly puedeMarcar = computed(() => this.gestor() || this.roles().includes('Maestro'));
  readonly administrador = computed(() => this.roles().includes('Administrador'));
  readonly gestor = computed(() => this.administrador() ||
    this.roles().some(role => role === 'Director' || role === 'Secretaria'));
  readonly rows = signal<StaffRow[]>([]);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly message = signal('');
  readonly selected = signal<StaffRow | null>(null);
  readonly estados = ['PRESENTE', 'TARDANZA', 'AUSENTE', 'PERMISO'];

  fecha = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Guatemala' }).format(new Date());
  loadedDate = '';
  estado = 'PRESENTE';
  horaEntrada = '';
  observacion = '';
  motivo = '';

  readonly puedeVerPuntualidad = computed(() =>
    this.roles().some(rol => rol === 'Director' || rol === 'Administrador')
  );
  readonly filasPuntualidad = signal<FilaPuntualidad[] | null>(null);
  readonly categorias = ['A tiempo', 'Tardanza', 'Sin marcaje', 'Ausente', 'Permiso', 'Sin ficha'];
  readonly totalesPuntualidad = computed(() => {
    const conteo = new Map<string, number>(this.categorias.map(categoria => [categoria, 0]));
    for (const fila of this.filasPuntualidad() ?? []) {
      conteo.set(fila.puntualidad, (conteo.get(fila.puntualidad) ?? 0) + 1);
    }
    return conteo;
  });

  readonly hoyPuntualidad = new Intl.DateTimeFormat('sv-SE', {
    timeZone: 'America/Guatemala'
  }).format(new Date());

  fechaPuntualidad = this.hoyPuntualidad;
  fechaPuntualidadConsultada = '';

  consultarPuntualidad(): void {
    if (!this.puedeVerPuntualidad() || this.busy() || !this.fechaPuntualidad) return;
    const fecha = this.fechaPuntualidad;
    this.filasPuntualidad.set(null);
    this.run(this.http.get<FilaPuntualidad[]>(this.url + '/punctuality', {
      params: { fecha }
    }), filas => {
      this.fechaPuntualidadConsultada = fecha;
      this.filasPuntualidad.set(filas);
    });
  }

  ngOnInit(): void {
    this.run(this.session.getCurrentSession(), session => {
      this.roles.set([...session.roles]);
      if (this.gestor()) this.load();
    });
  }

  load(): void {
    this.rows.set([]);
    this.selected.set(null);
    this.loadedDate = '';
    const fecha = this.fecha;
    this.run(this.http.get<StaffRow[]>(this.url, { params: { fecha } }), rows => {
      this.rows.set(rows);
      this.loadedDate = fecha;
    });
  }

  formatDate(iso: string): string {
    if (!iso) return '';

    const [year, month, day] = iso.split('-');
    return `${day}/${month}/${year}`;
  }

  markEntry(): void {
    this.message.set('');
    this.run(this.http.post<EntryResult>(this.url + '/entry', {}), result => {
      const { Fecha, HoraEntrada, Estado } = result.registro;
      this.message.set(`Entrada del ${this.formatDate(Fecha)} a las ${HoraEntrada}. Estado: ${Estado}.`);
      if (this.gestor()) this.load();
    });
  }

  edit(row: StaffRow): void {
    this.estado = row.estado ?? 'PRESENTE';
    this.horaEntrada = row.horaEntrada ?? '';
    this.observacion = row.observacion ?? '';
    this.motivo = '';
    this.selected.set(row);
  }

  approve(row: StaffRow): void {
    this.write('approve', row);
  }

  save(): void {
    const row = this.selected();
    if (row) this.write(row.version ? 'correct' : 'register', row);
  }

  requiresTime(): boolean {
    return this.estado === 'PRESENTE' || this.estado === 'TARDANZA';
  }

  private write(action: 'approve' | 'correct' | 'register', row: StaffRow): void {
    if (this.fecha !== this.loadedDate) return;
    const key = { personalId: row.personalId, fecha: this.loadedDate, version: row.version };
    const body = action === 'approve' ? key : {
      ...key,
      estado: this.estado,
      horaEntrada: this.requiresTime()
        ? (this.horaEntrada.length === 5 ? this.horaEntrada + ':00' : this.horaEntrada || null)
        : null,
      observacion: this.observacion.trim() || null,
      motivo: this.motivo.trim() || null
    };
    this.message.set('');
    this.run(this.http.post(this.url + '/' + action, body), () => {
      this.message.set('Asistencia actualizada.');
      this.load();
    });
  }

  private run<T>(request: Observable<T>, onSuccess: (value: T) => void): void {
    this.busy.set(true);
    this.error.set('');
    request.pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: value => {
          this.busy.set(false);
          onSuccess(value);
        },
        error: (error: HttpErrorResponse) => {
          this.busy.set(false);
          this.error.set(error.error?.message ?? 'No se pudo completar la operación.');
        }
      });
  }
}
