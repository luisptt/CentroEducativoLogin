import { CommonModule } from '@angular/common';

import {
  HttpClient,
  HttpErrorResponse,
  HttpParams
} from '@angular/common/http';

import {
  Component,
  inject,
  OnInit,
  signal
} from '@angular/core';

import { FormsModule } from '@angular/forms';

// Modelos recibidos desde la API .NET 8

interface CicloEscolar {
  cicloEscolarId: number;
  anio: number;
  fechaInicio: string;
  fechaFin: string;
}

interface RankingAsistencia {
  posicionRanking: number | null;
  gradoSeccionCicloId: number;
  grado: string;
  seccion: string;
  inscritos: number;
  registrados: number;
  presentes: number;
  tardanzas: number;
  ausentes: number;
  justificadas: number;
  sinRegistro: number;
  porcentajeAsistencia: number | null;
  estadoCaptura: string;
}

interface EstudianteAusente {
  inscripcionEstudianteId: number;
  estudianteId: number;
  codigoMineduc: string | null;
  nombreCompleto: string;
  estado: string;
  observacion: string | null;
}

@Component({
  selector: 'app-attendance-dashboard-page',
  standalone: true,

  imports: [
    CommonModule,
    FormsModule
  ],

  template: `
    <section class="attendance-dashboard">

      <header class="page-header">

        <h1>Dashboard de asistencia académica</h1>

        <p>
          Consulta los grupos con menor asistencia
          y revisa los estudiantes ausentes.
        </p>

      </header>

      <!-- FILTROS -->

      <section class="filters-panel">

        <h2>Filtros de consulta</h2>

        <div class="filters-grid">

          <div class="field">

            <label for="ciclo">
              Ciclo escolar
            </label>

            <select
              id="ciclo"
              name="ciclo"
              [(ngModel)]="cicloEscolarId"
              (ngModelChange)="limpiarResultados()">

              <option [ngValue]="0">
                Seleccionar ciclo
              </option>

              <option
                *ngFor="let ciclo of ciclos()"
                [ngValue]="ciclo.cicloEscolarId">

                {{ ciclo.anio }}

              </option>

            </select>

          </div>

          <div class="field">

            <label for="periodo">
              Período
            </label>

            <select
              id="periodo"
              disabled>

              <option>
                Día
              </option>

            </select>

          </div>

          <div class="field">

            <label for="fecha">
              Fecha
            </label>

            <div class="fecha-control">

              <input
                id="fecha"
                name="fecha"
                type="text"
                class="fecha-visual"
                placeholder="DD/MM/AAAA"
                maxlength="10"
                inputmode="numeric"
                autocomplete="off"
                [(ngModel)]="fechaTexto"
                (ngModelChange)="actualizarFechaTexto($event)"
              />

              <button
                type="button"
                class="boton-calendario"
                aria-label="Abrir calendario"
                title="Seleccionar fecha"
                (click)="calendarioNativo.showPicker()">

                <span aria-hidden="true">📅</span>

              </button>

              <input
                #calendarioNativo
                type="date"
                class="fecha-calendario-nativo"
                tabindex="-1"
                aria-hidden="true"
                [value]="fecha"
                (change)="seleccionarFechaCalendario(calendarioNativo.value)"
              />

            </div>

          </div>

          <div class="field action-field">

            <button
              type="button"
              class="primary-button"
              [disabled]="cargando()"
              (click)="consultarAsistencia()">

              {{
                cargando()
                  ? 'Consultando...'
                  : 'Consultar asistencia'
              }}

            </button>

          </div>

        </div>

      </section>

      <!-- MENSAJES -->

      <p
        *ngIf="error()"
        class="error-message"
        role="alert">

        {{ error() }}

      </p>

      <p
        *ngIf="mensaje()"
        class="info-message">

        {{ mensaje() }}

      </p>

      <!-- RANKING -->

      <section
        *ngIf="ranking().length > 0"
        class="results-panel">

        <div class="section-heading">

          <h2>
            Ranking de asistencia por grupo
          </h2>

          <p>
            Fecha consultada:
            {{ formatearFecha(fechaConsultada()) }}
          </p>

        </div>

        <p class="help-text">
          Los grupos con menor porcentaje de
          asistencia aparecen primero. Los grupos
          con captura incompleta no reciben
          una posición en el ranking.
        </p>

        <div class="table-wrapper">

          <table>

            <thead>

              <tr>
                <th>Posición</th>
                <th>Grado</th>
                <th>Sección</th>
                <th>Inscritos</th>
                <th>Registrados</th>
                <th>Presentes</th>
                <th>Tardanzas</th>
                <th>Ausentes</th>
                <th>Justificadas</th>
                <th>Sin registro</th>
                <th>Asistencia</th>
                <th>Captura</th>
                <th>Acción</th>
              </tr>

            </thead>

            <tbody>

              <tr *ngFor="let grupo of ranking()">

                <td>
                  {{
                    grupo.posicionRanking ?? '—'
                  }}
                </td>

                <td class="columna-grado">

                  <span class="grado-completo">
                    {{ grupo.grado }}
                  </span>

                  <span
                    class="grado-abreviado"
                    [title]="grupo.grado">

                    {{ abreviarGrado(grupo.grado) }}

                  </span>

                </td>

                <td>
                  {{ grupo.seccion }}
                </td>

                <td>
                  {{ grupo.inscritos }}
                </td>

                <td>
                  {{ grupo.registrados }}
                </td>

                <td>
                  {{ grupo.presentes }}
                </td>

                <td>
                  {{ grupo.tardanzas }}
                </td>

                <td>
                  {{ grupo.ausentes }}
                </td>

                <td>
                  {{ grupo.justificadas }}
                </td>

                <td>
                  {{ grupo.sinRegistro }}
                </td>

                <td>

                  <ng-container
                    *ngIf="
                      grupo.porcentajeAsistencia !== null;
                      else porcentajeVacio
                    ">

                    {{
                      grupo.porcentajeAsistencia
                        | number:'1.2-2'
                    }}%

                  </ng-container>

                  <ng-template #porcentajeVacio>
                    —
                  </ng-template>

                </td>

                <td>
                  {{ grupo.estadoCaptura }}
                </td>

                <td>

                  <button
                    type="button"
                    class="secondary-button"
                    (click)="verAusentes(grupo)">

                    Ver ausentes

                  </button>

                </td>

              </tr>

            </tbody>

          </table>

        </div>

      </section>

      <!-- DETALLE DE AUSENTES -->

      <section
        *ngIf="grupoSeleccionado() as grupo"
        class="results-panel">

        <div class="section-heading">

          <h2>
            Estudiantes ausentes
          </h2>

          <p>
            {{ grupo.grado }}
            - Sección {{ grupo.seccion }}
          </p>

          <p>
            Fecha: {{ formatearFecha(fechaConsultada()) }}
          </p>

        </div>

        <p *ngIf="cargandoAusentes()">
          Consultando estudiantes...
        </p>

        <div
          *ngIf="
            !cargandoAusentes()
            && !error()
            && ausentes().length === 0
          "
          class="info-message">

          No existen estudiantes registrados
          como ausentes para esta consulta.

        </div>

        <div
          *ngIf="ausentes().length > 0"
          class="table-wrapper">

          <table>

            <thead>

              <tr>
                <th>Nombre del estudiante</th>
                <th>Código MINEDUC</th>
                <th>Estado</th>
                <th>Observación</th>
              </tr>

            </thead>

            <tbody>

              <tr
                *ngFor="let estudiante of ausentes()">

                <td>
                  {{ estudiante.nombreCompleto }}
                </td>

                <td>
                  {{ estudiante.codigoMineduc ?? '—' }}
                </td>

                <td>
                  {{ estudiante.estado }}
                </td>

                <td>
                  {{ estudiante.observacion ?? '—' }}
                </td>

              </tr>

            </tbody>

          </table>

        </div>

      </section>

    </section>
  `,

  styles: [`

    .attendance-dashboard {
      padding: 24px;
      max-width: 1500px;
      margin: 0 auto;
      color: #20364b;
    }

    .page-header {
      margin-bottom: 24px;
    }

    .page-header h1 {
      font-size: 28px;
      margin-bottom: 8px;
    }

    .page-header p {
      color: #637487;
    }

    .filters-panel,
    .results-panel {
      background: #ffffff;
      border: 1px solid #dce4eb;
      border-radius: 12px;
      padding: 24px;
      margin-bottom: 24px;
    }

    .filters-panel h2,
    .results-panel h2 {
      font-size: 19px;
      margin-bottom: 16px;
    }

    .filters-grid {
      display: grid;
      grid-template-columns:
        repeat(4, minmax(180px, 1fr));
      gap: 16px;
      align-items: end;
    }

    .field {
      display: flex;
      flex-direction: column;
      gap: 7px;
    }

    .field label {
      font-size: 14px;
      font-weight: 600;
    }

    .field select,
    .field input {
      width: 100%;
      padding: 11px;
      border: 1px solid #bfcbd6;
      border-radius: 7px;
      background: white;
      color: #20364b;
      box-sizing: border-box;
    }

    button {
      font: inherit;
      cursor: pointer;
      border-radius: 7px;
      padding: 10px 14px;
    }

    button:disabled {
      opacity: 0.6;
      cursor: not-allowed;
    }

    .primary-button {
      width: 100%;
      background: #143a57;
      color: white;
      border: none;
      font-weight: 600;
    }

    .primary-button:hover:not(:disabled) {
      background: #205779;
    }

    .secondary-button {
      background: #eaf2f8;
      color: #143a57;
      border: 1px solid #b4ccde;
      white-space: nowrap;
    }

    .secondary-button:hover {
      background: #dceaf5;
    }

    .section-heading {
      margin-bottom: 14px;
    }

    .section-heading p {
      color: #637487;
      margin: 4px 0;
    }

    .help-text {
      font-size: 14px;
      color: #637487;
      margin-bottom: 16px;
    }

    .table-wrapper {
      width: 100%;
      overflow-x: auto;
    }

    table {
      border-collapse: collapse;
      width: 100%;
      background: white;
      font-size: 14px;
    }

    th,
    td {
      padding: 12px;
      text-align: left;
      border-bottom: 1px solid #e4eaf0;
      white-space: nowrap;
    }

    th {
      background: #edf3f8;
      color: #143a57;
      font-weight: 700;
    }

    tbody tr:hover {
      background: #f7fafc;
    }

    .error-message {
      padding: 14px;
      color: #a52d2d;
      background: #fff1f0;
      border: 1px solid #f0cbcb;
      border-radius: 8px;
      margin-bottom: 16px;
    }

    .info-message {
      padding: 14px;
      color: #41617b;
      background: #eef5fa;
      border-radius: 8px;
      margin-bottom: 16px;
    }

    @media (max-width: 900px) {

      .filters-grid {
        grid-template-columns:
          repeat(2, minmax(0, 1fr));
      }

    }

    @media (max-width: 600px) {

      .attendance-dashboard {
        padding: 12px;
      }

      .filters-grid {
        grid-template-columns: 1fr;
      }

    }

    .fecha-regional {
      display: block;
      margin-top: 5px;
      color: #637487;
      font-size: 12px;
    }

    .grado-completo {
      display: inline;
    }

    .grado-abreviado {
      display: none;
    }

    @media (max-width: 900px) {

      .grado-completo {
        display: none;
      }

      .grado-abreviado {
        display: inline;
      }

      .columna-grado {
        min-width: 90px;
      }

    }

    .fecha-control {
      position: relative;
      display: flex;
      width: 100%;
      align-items: center;
    }

    .fecha-control .fecha-visual {
      width: 100%;
      height: 44px;
      padding: 10px 48px 10px 12px;
      border: 1px solid #bfcbd6;
      border-radius: 7px;
      background: #ffffff;
      color: #20364b;
      box-sizing: border-box;
    }

    .fecha-control .boton-calendario {
      position: absolute;
      right: 4px;
      top: 4px;
      width: 36px;
      height: 36px;
      padding: 0;
      border: none;
      background: transparent;
      color: #20364b;
      cursor: pointer;
    }

    .fecha-control .boton-calendario:hover {
      background: #eef3f7;
    }

    .fecha-calendario-nativo {
      position: absolute;
      right: 0;
      bottom: 0;
      width: 1px;
      height: 1px;
      opacity: 0;
      pointer-events: none;
    }

  `]
})

export class AttendanceDashboardPage implements OnInit {

  private readonly http = inject(HttpClient);

  // Datos del dashboard

  readonly ciclos = signal<CicloEscolar[]>([]);

  readonly ranking = signal<RankingAsistencia[]>([]);

  readonly ausentes = signal<EstudianteAusente[]>([]);

  readonly grupoSeleccionado =
    signal<RankingAsistencia | null>(null);

  // Estados de la interfaz

  readonly cargando = signal(false);

  readonly cargandoAusentes = signal(false);

  readonly error = signal('');

  readonly mensaje = signal('');

  readonly fechaConsultada = signal('');

  // Filtros iniciales

  cicloEscolarId = 0;

  // Formato utilizado por la API
  fecha = '2026-03-04';

  // Formato visible para el usuario
  fechaTexto = '04/03/2026';

  // Identificadores para ignorar respuestas obsoletas

  private solicitudRankingId = 0;

  private solicitudAusentesId = 0;

  ngOnInit(): void {

    this.cargarCiclos();

  }

  // Cargar ciclos disponibles desde SQL Server

  private cargarCiclos(): void {

    this.http
      .get<CicloEscolar[]>(
        '/api/reports/attendance/cycles'
      )
      .subscribe({

        next: ciclos => {

          this.ciclos.set(ciclos);

          const ciclo2026 = ciclos.find(
            ciclo => ciclo.anio === 2026
          );

          if (ciclo2026) {

            this.cicloEscolarId =
              ciclo2026.cicloEscolarId;

          }

          this.mensaje.set(
            'Selecciona los filtros y presiona Consultar asistencia.'
          );

        },

        error: error => {

          this.mostrarError(error);

        }

      });

  }

  // Limpiar resultados cuando cambian los filtros

  limpiarResultados(): void {

    this.solicitudRankingId++;

    this.solicitudAusentesId++;

    this.ranking.set([]);

    this.ausentes.set([]);

    this.grupoSeleccionado.set(null);

    this.error.set('');

    this.mensaje.set('');

    this.fechaConsultada.set('');

    this.cargando.set(false);

    this.cargandoAusentes.set(false);

  }

  // Obtener ranking diario

  consultarAsistencia(): void {

    this.limpiarResultados();

    if (!this.cicloEscolarId || !this.fecha) {

      this.error.set(
        'Selecciona el ciclo escolar y la fecha.'
      );

      return;

    }

    const ciclo = this.ciclos().find(
      item =>
        item.cicloEscolarId ===
        this.cicloEscolarId
    );

    if (!ciclo) {

      this.error.set(
        'El ciclo escolar seleccionado no existe.'
      );

      return;

    }

    if (
      this.fecha < ciclo.fechaInicio ||
      this.fecha > ciclo.fechaFin
    ) {

      this.error.set(
        'La fecha debe estar dentro del ciclo escolar seleccionado.'
      );

      return;

    }

    const solicitudId = ++this.solicitudRankingId;

    const cicloSolicitado = this.cicloEscolarId;

    const fechaSolicitada = this.fecha;

    this.cargando.set(true);

    const params = new HttpParams()
      .set(
        'cicloEscolarId',
        String(cicloSolicitado)
      )
      .set(
        'fecha',
        fechaSolicitada
      );

    this.http
      .get<RankingAsistencia[]>(
        '/api/reports/attendance/daily-ranking',
        { params }
      )
      .subscribe({

        next: resultado => {

          if (
            solicitudId !== this.solicitudRankingId
          ) {
            return;
          }

          this.ranking.set(resultado);

          this.fechaConsultada.set(
            fechaSolicitada
          );

          this.cargando.set(false);

          if (resultado.length === 0) {

            this.mensaje.set(
              'No se encontraron datos para esta consulta.'
            );

          }

        },

        error: error => {

          if (
            solicitudId !== this.solicitudRankingId
          ) {
            return;
          }

          this.cargando.set(false);

          this.mostrarError(error);

        }

      });

  }

  // Consultar estudiantes ausentes de un grupo

  verAusentes(
    grupo: RankingAsistencia
  ): void {

    if (
      !this.cicloEscolarId ||
      !this.fechaConsultada()
    ) {
      return;
    }

    const solicitudId = ++this.solicitudAusentesId;

    const cicloSolicitado = this.cicloEscolarId;

    const fechaSolicitada = this.fechaConsultada();

    this.error.set('');

    this.ausentes.set([]);

    this.grupoSeleccionado.set(grupo);

    this.cargandoAusentes.set(true);

    const params = new HttpParams()
      .set(
        'cicloEscolarId',
        String(cicloSolicitado)
      )
      .set(
        'fecha',
        fechaSolicitada
      )
      .set(
        'gradoSeccionCicloId',
        String(grupo.gradoSeccionCicloId)
      );

    this.http
      .get<EstudianteAusente[]>(
        '/api/reports/attendance/daily-absences',
        { params }
      )
      .subscribe({

        next: resultado => {

          if (
            solicitudId !== this.solicitudAusentesId
          ) {
            return;
          }

          this.ausentes.set(resultado);

          this.cargandoAusentes.set(false);

        },

        error: error => {

          if (
            solicitudId !== this.solicitudAusentesId
          ) {
            return;
          }

          this.cargandoAusentes.set(false);

          this.mostrarError(error);

        }

      });

  }

  // Traducir errores HTTP a mensajes en español

  private mostrarError(
    error: HttpErrorResponse
  ): void {

    if (error.status === 401) {

      this.error.set(
        'Tu sesión no está autorizada. Inicia sesión nuevamente.'
      );

      return;

    }

    if (error.status === 403) {

      this.error.set(
        'No tienes permisos para consultar este reporte.'
      );

      return;

    }

    if (error.status === 400) {

      this.error.set(
        'Los filtros enviados no son válidos.'
      );

      return;

    }

    this.error.set(
      'No fue posible consultar el servidor. Verifica la conexión con la API.'
    );

  }

  formatearFecha(fechaIso: string): string {

    if (
      !/^\d{4}-\d{2}-\d{2}$/.test(fechaIso)
    ) {
      return '—';
    }

    const [anio, mes, dia] =
      fechaIso.split('-');

    return `${dia}/${mes}/${anio}`;
  }

  abreviarGrado(nombre: string): string {

    const ordinales: Record<string, string> = {
      'Primero': '1ro.',
      'Segundo': '2do.',
      'Tercero': '3ro.',
      'Cuarto': '4to.',
      'Quinto': '5to.',
      'Sexto': '6to.'
    };

    if (nombre.includes('Bachillerato')) {

      const ordinal = nombre.split(' ')[0];

      return `${ordinales[ordinal] ?? ordinal} bach.`;
    }

    if (nombre.includes('Básico')) {

      const ordinal = nombre.split(' ')[0];

      return `${ordinales[ordinal] ?? ordinal} bás.`;
    }

    if (nombre.includes('Primaria')) {

      const ordinal = nombre.split(' ')[0];

      if (ordinales[ordinal]) {
        return `${ordinales[ordinal]} prim.`;
      }
    }

    if (nombre === 'Pre-Primaria') {
      return 'Preprim.';
    }

    return nombre;
  }

  actualizarFechaTexto(valor: string): void {

    const coincidencia =
      /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(
        valor.trim()
      );

    if (!coincidencia) {

      this.fecha = '';

      this.limpiarResultados();

      return;
    }

    const dia = Number(coincidencia[1]);
    const mes = Number(coincidencia[2]);
    const anio = Number(coincidencia[3]);

    const fechaValidacion = new Date(
      Date.UTC(anio, mes - 1, dia)
    );

    const fechaCorrecta =
      fechaValidacion.getUTCFullYear() === anio
      && fechaValidacion.getUTCMonth() === mes - 1
      && fechaValidacion.getUTCDate() === dia;

    if (!fechaCorrecta) {

      this.fecha = '';

      this.limpiarResultados();

      return;
    }

    const mesTexto = String(mes).padStart(2, '0');

    const diaTexto = String(dia).padStart(2, '0');

    this.fecha =
      `${anio}-${mesTexto}-${diaTexto}`;

    this.limpiarResultados();
  }

  seleccionarFechaCalendario(
    fechaIso: string
  ): void {

    if (!fechaIso) {
      return;
    }

    this.fecha = fechaIso;

    this.fechaTexto =
      this.formatearFecha(fechaIso);

    this.limpiarResultados();
  }

}