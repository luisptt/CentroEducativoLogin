
import {
  Component,
  OnDestroy,
  computed,
  inject,
  signal
} from '@angular/core';

import {
  ActivatedRoute,
  Router,
  RouterLink
} from '@angular/router';

import {
  SessionRecoveryService
} from '../../../core/auth/session-recovery.service';

@Component({
  selector: 'app-session-unavailable-page',
  imports: [
    RouterLink
  ],
  templateUrl: './session-unavailable-page.html',
  styleUrl: './session-unavailable-page.scss'
})
export class SessionUnavailablePage
  implements OnDestroy {

  private readonly route =
    inject(ActivatedRoute);

  private readonly router =
    inject(Router);

  private readonly recovery =
    inject(SessionRecoveryService);

  readonly retrying =
    signal(false);

  readonly issue =
    this.recovery.recoveryIssue;

  // Hora actual utilizada para actualizar
  // la cuenta regresiva en pantalla.
  private readonly currentTime =
    signal(Date.now());

  readonly remainingSeconds =
    computed(() => {

      if (
        this.issue()?.kind !== 'rate-limited'
      ) {
        return null;
      }

      const deadline =
        this.recovery.retryNotBeforeEpochMs();

      if (deadline === null) {
        return null;
      }

      return Math.max(
        0,
        Math.ceil(
          (deadline - this.currentTime()) / 1000
        )
      );
    });

  readonly isRateLimitActive =
    computed(
      () => (this.remainingSeconds() ?? 0) > 0
    );

  readonly message =
    computed(() => {

      if (
        this.issue()?.kind === 'rate-limited'
      ) {
        return (
          'Se alcanzó temporalmente el límite ' +
          'de solicitudes. Tu sesión no ' +
          'necesariamente ha expirado.'
        );
      }

      return (
        'No fue posible comprobar tu sesión ' +
        'debido a un problema temporal de ' +
        'conexión o disponibilidad del servidor.'
      );
    });

  private readonly intervalId:
    ReturnType<typeof setInterval>;

  constructor() {

    // Actualizar el contador cada segundo.
    this.intervalId = setInterval(() => {
      this.currentTime.set(Date.now());
    }, 1000);
  }

  retry(): void {

    // Evitar solicitudes repetidas.
    if (
      this.retrying() ||
      this.isRateLimitActive()
    ) {
      return;
    }

    const requestedUrl =
      this.route.snapshot.queryParamMap
        .get('returnUrl');

    // Permitir únicamente rutas internas.
    const returnUrl =
      requestedUrl !== null &&
      requestedUrl.startsWith('/') &&
      !requestedUrl.startsWith('//') &&
      !requestedUrl.startsWith('/\\') &&
      !requestedUrl.startsWith(
        '/session-unavailable'
      )
        ? requestedUrl
        : '/dashboard';

    this.retrying.set(true);

    // El guard volverá a comprobar
    // la autenticación automáticamente.
    void this.router
      .navigateByUrl(returnUrl)
      .finally(() => {
        this.retrying.set(false);
      });
  }

  ngOnDestroy(): void {
    clearInterval(this.intervalId);
  }
}
