import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';

@Component({
  imports: [FormsModule, RouterLink],
  templateUrl: './recuperacion-page.html',
  styleUrl: './recuperacion-page.scss'
})
export class RecuperacionPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly destroy = inject(DestroyRef);
  private readonly base = '/api/authentication/password-recovery';
  private readonly usuario = this.route.snapshot.queryParamMap.get('usuario');
  private readonly token = this.route.snapshot.queryParamMap.get('token');

  readonly modo = this.route.snapshot.data['modo'] as 'solicitud' | 'cambio' | 'confirmar' | 'correo' | 'mfa';
  readonly enlaceValido = !!(this.usuario && this.token);
  readonly ocupado = signal(false);
  readonly mensaje = signal('');
  readonly error = signal('');
  readonly codigoEmitido = signal('');
  readonly vence = signal('');
  email = '';
  clave = '';
  repetir = '';
  nombre = '';
  motivo = '';
  totp = '';

  constructor() {
    if (this.usuario || this.token)
      void this.router.navigate([], { relativeTo: this.route, queryParams: {}, replaceUrl: true });
  }

  enviar(): void {
    if (this.ocupado()) return;
    if (this.modo === 'cambio' && this.clave !== this.repetir) {
      this.error.set('Las contraseñas deben coincidir.');
      return;
    }
    if ((this.modo === 'cambio' || this.modo === 'confirmar') && !this.enlaceValido) {
      this.error.set('Abre un enlace válido desde el correo recibido.');
      return;
    }

    this.ocupado.set(true);
    this.error.set('');
    this.mensaje.set('');
    this.codigoEmitido.set('');
    const link = { usuario: this.usuario, token: this.token };
    const solicitud = {
      solicitud: () => this.http.post(this.base + '/request', { email: this.email.trim() }),
      cambio: () => this.http.post(this.base + '/reset', { ...link, nuevaContrasena: this.clave }),
      confirmar: () => this.http.post(this.base + '/confirm-email', link),
      correo: () => this.http.post('/api/account/email-confirmation/request', {}),
      mfa: () => this.http.post('/api/mfa-recovery/authorize', {
        usuario: this.nombre.trim(), motivo: this.motivo.trim(),
        claveAdministrador: this.clave, totp: this.totp.trim()
      })
    }[this.modo]();

    this.clave = '';
    this.repetir = '';
    this.totp = '';
    solicitud.pipe(takeUntilDestroyed(this.destroy), finalize(() => this.ocupado.set(false)))
      .subscribe({
        next: value => {
          const result = value as { message?: string; codigo?: string; venceEnUtc?: string };
          this.mensaje.set(result.message ?? 'Reemplazo de MFA autorizado.');
          this.codigoEmitido.set(result.codigo ?? '');
          this.vence.set(result.venceEnUtc ?? '');
        },
        error: (err: HttpErrorResponse) => {
          this.error.set(err.error?.message ?? `No se completó la operación (HTTP ${err.status}).`);
        }
      });
  }
}
