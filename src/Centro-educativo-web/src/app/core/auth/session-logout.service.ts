
import {
  inject,
  Injectable,
  signal
} from '@angular/core';

import {
  Router
} from '@angular/router';

import {
  finalize
} from 'rxjs';

import {
  AuthenticationApiService
} from './authentication-api.service';

import {
  AuthSessionService
} from './auth-session.service';

@Injectable({
  providedIn: 'root'
})
export class SessionLogoutService {

  private readonly authenticationApi =
    inject(AuthenticationApiService);

  private readonly authSession =
    inject(AuthSessionService);

  private readonly router =
    inject(Router);

  readonly loggingOut = signal(false);

  readonly errorMessage =
    signal<string | null>(null);

  /**
   * Cierra la sesion de forma segura.
   *
   * 1. Solicita la revocacion del Refresh Token.
   * 2. El backend elimina la cookie HttpOnly.
   * 3. Angular elimina el JWT de memoria.
   * 4. Redirige al login.
   */
  logout(): void {

    // Evitar solicitudes duplicadas.
    if (this.loggingOut()) {
      return;
    }

    this.loggingOut.set(true);
    this.errorMessage.set(null);

    this.authenticationApi
      .logout()
      .pipe(
        finalize(() => {
          this.loggingOut.set(false);
        })
      )
      .subscribe({

        next: () => {

          // Solo limpiar el JWT cuando
          // el backend confirma el logout.
          this.authSession.clear();

          // Evitar que el usuario regrese
          // a la pantalla protegida mediante
          // el boton Atras del navegador.
          void this.router.navigateByUrl(
            '/login',
            {
              replaceUrl: true
            }
          );
        },

        error: () => {

          // No afirmar que la sesion fue
          // revocada si el servidor no pudo
          // confirmar el cierre.
          const message =
            'No fue posible confirmar el cierre ' +
            'de sesion con el servidor. ' +
            'Verifique la conexion e intentelo ' +
            'nuevamente.';

          this.errorMessage.set(message);

          // Mensaje temporal visible mientras
          // integramos las notificaciones UI.
          window.alert(message);
        }
      });
  }
}
