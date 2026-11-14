
import { DatePipe } from '@angular/common';
import {
  HttpClient,
  HttpErrorResponse
} from '@angular/common/http';
import {
  Component,
  inject,
  OnInit,
  signal
} from '@angular/core';
import { RouterLink } from '@angular/router';

interface UsuarioDesactivadoReporte {
  usuarioId: string;
  usuarioDesactivado: string;
  desactivadoPor: string | null;
  rolResponsable: string | null;
  fechaDesactivacionUtc: string;
  identificadorAuditoria: string | null;
}

@Component({
  selector: 'app-deactivated-users-report-page',
  standalone: true,
  imports: [
    DatePipe,
    RouterLink
  ],
  templateUrl: './deactivated-users-report-page.html',
  styleUrl: './deactivated-users-report-page.scss'
})
export class DeactivatedUsersReportPage implements OnInit {

  private readonly http = inject(HttpClient);

  readonly registros = signal<UsuarioDesactivadoReporte[]>([]);
  readonly cargando = signal(false);
  readonly cargado = signal(false);
  readonly error = signal('');

  ngOnInit(): void {
    this.cargarReporte();
  }

  cargarReporte(): void {

    if (this.cargando()) {
      return;
    }

    this.cargando.set(true);
    this.cargado.set(false);
    this.error.set('');
    this.registros.set([]);

    this.http.get<UsuarioDesactivadoReporte[]>(
      '/api/admin/reports/deactivated-users'
    ).subscribe({

      next: resultado => {
        this.registros.set(resultado);
        this.cargando.set(false);
        this.cargado.set(true);
      },

      error: (err: HttpErrorResponse) => {

        this.cargando.set(false);

        if (err.status === 401) {
          this.error.set(
            'Tu sesión no está autorizada. Inicia sesión nuevamente.'
          );
        }
        else if (err.status === 403) {
          this.error.set(
            'No tienes permisos para consultar este reporte.'
          );
        }
        else {
          this.error.set(
            'No fue posible cargar el reporte de auditoría.'
          );
        }

      }

    });
  }
}
