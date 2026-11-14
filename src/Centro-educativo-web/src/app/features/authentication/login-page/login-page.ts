import { HttpClient } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import {
  Component,
  DestroyRef,
  HostListener,
  InjectionToken,
  OnDestroy,
  inject,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  Validators
} from '@angular/forms';
import {
  Router,
  RouterLink
} from '@angular/router';
import QRCode from 'qrcode';
import { finalize } from 'rxjs';

import {
  AuthenticationChallengePurpose,
  AuthenticatorSetupResponse
} from '../../../core/auth/auth.models';

import { AuthenticationApiService } from '../../../core/auth/authentication-api.service';
import { AuthSessionService } from '../../../core/auth/auth-session.service';
import {
  ApiError,
  mapApiError
} from '../../../core/http/api-error';

type LoginStep =
  | 'password'
  | AuthenticationChallengePurpose
  | 'authenticated';

type CopyStatus =
  | 'idle'
  | 'copied'
  | 'failed';

interface AuthenticatorSetupView {
  readonly sharedKey: string;
  readonly challengeExpiresAtUtc: string;
}

export type AuthenticatorQrCodeGenerator = (
  authenticatorUri: string
) => Promise<string>;

export interface AuthenticatorClipboard {
  writeText(value: string): Promise<void>;
}

export const AUTHENTICATOR_QR_CODE_GENERATOR =
  new InjectionToken<AuthenticatorQrCodeGenerator>(
    'AUTHENTICATOR_QR_CODE_GENERATOR',
    {
      providedIn: 'root',
      factory: () => authenticatorUri =>
        QRCode.toDataURL(
          authenticatorUri,
          {
            errorCorrectionLevel: 'M',
            margin: 2,
            width: 256,
            color: {
              dark: '#0f172aff',
              light: '#ffffffff'
            }
          }
        )
    }
  );

export const AUTHENTICATOR_CLIPBOARD =
  new InjectionToken<AuthenticatorClipboard | null>(
    'AUTHENTICATOR_CLIPBOARD',
    {
      providedIn: 'root',
      factory: () => {
        if (
          typeof navigator === 'undefined' ||
          navigator.clipboard === undefined
        ) {
          return null;
        }

        return navigator.clipboard;
      }
    }
  );

@Component({
  selector: 'app-login-page',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    RouterLink
  ],
  templateUrl: './login-page.html',
  styleUrl: './login-page.scss'
})
export class LoginPage implements OnDestroy {
  private readonly authenticationApi =
    inject(AuthenticationApiService);

  private readonly session =
    inject(AuthSessionService);

  private readonly router =
    inject(Router);

  private readonly destroyRef =
    inject(DestroyRef);

  private readonly generateQrCode =
    inject(AUTHENTICATOR_QR_CODE_GENERATOR);

  private readonly clipboard =
    inject(AUTHENTICATOR_CLIPBOARD);

  readonly step = signal<LoginStep>('password');
  readonly busy = signal(false);
  readonly error = signal<ApiError | null>(null);

  readonly challengeExpiresAtUtc =
    signal<string | null>(null);

  readonly challengeExpired = signal(false);

  readonly authenticatorSetup =
    signal<AuthenticatorSetupView | null>(null);

  readonly qrCodeDataUrl = signal<string | null>(null);
  readonly qrCodeGenerating = signal(false);
  readonly qrCodeError = signal<string | null>(null);

  readonly sharedKeyVisible = signal(false);
  readonly copyStatus = signal<CopyStatus>('idle');

  readonly maskedSharedKey =
    '•••• •••• •••• ••••';

  private challengeToken: string | null = null;

  private challengeRevision = 0;
  private sensitiveStateRevision = 0;

  private challengeExpirationTimer:
    ReturnType<typeof setTimeout> | null = null;

  readonly passwordForm = new FormGroup({
    userName: new FormControl('', {
      nonNullable: true,
      validators: [
        Validators.required,
        Validators.maxLength(256),
        Validators.pattern(/^[A-Za-z0-9._-]+$/)
      ]
    }),

    password: new FormControl('', {
      nonNullable: true,
      validators: [
        Validators.required,
        Validators.minLength(12),
        Validators.maxLength(128)
      ]
    })
  });

  readonly mfaForm = new FormGroup({
    code: new FormControl('', {
      nonNullable: true,
      validators: [
        Validators.required,
        Validators.pattern(/^\d{6}$/)
      ]
    })
  });

  private readonly recoveryHttp = inject(HttpClient);
  readonly recoveryCode = new FormControl('', { nonNullable: true });

  submitPassword(): void {
    if (this.busy()) {
      return;
    }

    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }

    this.clearChallengeState();
    this.challengeExpired.set(false);

    const requestRevision = this.challengeRevision;

    this.beginRequest();
    this.session.clear();

    const { userName, password } = this.passwordForm.getRawValue();
    const codigo = this.recoveryCode.value.trim();
    this.recoveryCode.reset();

    const request = codigo
      ? this.recoveryHttp.post<{
          challengePurpose: 'setupAuthenticator';
          challengeToken: string;
          challengeExpiresAtUtc: string;
        }>('/api/authentication/mfa-recovery/redeem', {
          usuario: userName, contrasena: password, codigo
        })
      : this.authenticationApi.passwordLogin({ userName, password });

    request.pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
          if (
            requestRevision !==
            this.challengeRevision
          ) {
            return;
          }

          this.challengeToken =
            response.challengeToken;

          this.passwordForm.controls.password
            .setValue('');

          this.mfaForm.reset();

          this.step.set(
            response.challengePurpose
          );

          this.startChallengeExpiration(
            response.challengeExpiresAtUtc
          );
        },

        error: requestError => {
          if (
            requestRevision !==
            this.challengeRevision
          ) {
            return;
          }

          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  prepareAuthenticator(): void {
    if (
      this.busy() ||
      this.challengeExpired() ||
      this.challengeToken === null
    ) {
      return;
    }

    const requestRevision = this.challengeRevision;

    this.beginRequest();

    this.authenticationApi
      .setupAuthenticator({
        challengeToken: this.challengeToken
      })
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
          if (
            requestRevision !==
              this.challengeRevision ||
            this.challengeExpired()
          ) {
            return;
          }

          if (
            !this.startChallengeExpiration(
              response.challengeExpiresAtUtc
            )
          ) {
            return;
          }

          this.setAuthenticatorSetup(response);
        },

        error: requestError => {
          if (
            requestRevision !==
            this.challengeRevision
          ) {
            return;
          }

          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  toggleSharedKeyVisibility(): void {
    if (
      this.authenticatorSetup() === null ||
      this.challengeExpired()
    ) {
      return;
    }

    this.sharedKeyVisible.update(
      isVisible => !isVisible
    );

    this.copyStatus.set('idle');
  }

  async copySharedKey(): Promise<void> {
    const setup = this.authenticatorSetup();

    if (
      setup === null ||
      this.challengeExpired()
    ) {
      return;
    }

    const sensitiveRevision =
      this.sensitiveStateRevision;

    this.copyStatus.set('idle');

    if (this.clipboard === null) {
      this.handleClipboardFailure(
        sensitiveRevision
      );

      return;
    }

    try {
      await this.clipboard.writeText(
        setup.sharedKey
      );

      if (
        sensitiveRevision !==
          this.sensitiveStateRevision ||
        this.authenticatorSetup() === null ||
        this.challengeExpired()
      ) {
        return;
      }

      this.copyStatus.set('copied');
    } catch {
      this.handleClipboardFailure(
        sensitiveRevision
      );
    }
  }

  submitMfa(): void {
    if (this.busy()) {
      return;
    }

    if (
      this.mfaForm.invalid ||
      this.challengeExpired() ||
      this.challengeToken === null
    ) {
      this.mfaForm.markAllAsTouched();
      return;
    }

    const requestRevision = this.challengeRevision;

    this.beginRequest();

    this.authenticationApi
      .verifyMfa({
        challengeToken: this.challengeToken,
        code:
          this.mfaForm.controls.code.value.trim()
      })
      .pipe(
        takeUntilDestroyed(this.destroyRef),
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
          if (
            requestRevision !==
              this.challengeRevision ||
            this.challengeExpired()
          ) {
            return;
          }

          try {
            this.session.setAuthentication(
              response
            );
          } catch (sessionError) {
            this.error.set(
              mapApiError(sessionError)
            );

            return;
          }

          this.passwordForm.controls.password
            .setValue('');

          this.clearChallengeState();
          this.challengeExpired.set(false);
          this.step.set('authenticated');

          void this.router.navigateByUrl(
            '/dashboard'
          );
        },

        error: requestError => {
          if (
            requestRevision !==
            this.challengeRevision
          ) {
            return;
          }

          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  restart(): void {
    this.session.clear();

    this.passwordForm.reset();

    this.clearChallengeState();

    this.challengeExpired.set(false);
    this.error.set(null);
    this.busy.set(false);
    this.step.set('password');
  }

  @HostListener('window:pagehide')
  handlePageHide(): void {
    const hadPendingChallenge =
      this.step() === 'setupAuthenticator' ||
      this.step() === 'verifyAuthenticator';

    this.passwordForm.controls.password
      .setValue('');

    this.clearChallengeState();
    this.busy.set(false);

    if (hadPendingChallenge) {
      this.challengeExpired.set(true);
    }
  }

  ngOnDestroy(): void {
    this.passwordForm.controls.password
      .setValue('');

    this.clearChallengeState();
  }

  private setAuthenticatorSetup(
    response: AuthenticatorSetupResponse
  ): void {
    this.clearAuthenticatorSecrets();

    this.authenticatorSetup.set({
      sharedKey: response.sharedKey,
      challengeExpiresAtUtc:
        response.challengeExpiresAtUtc
    });

    void this.generateAuthenticatorQr(
      response.authenticatorUri,
      response.sharedKey
    );
  }

  private async generateAuthenticatorQr(
    authenticatorUri: string,
    sharedKey: string
  ): Promise<void> {
    const sensitiveRevision =
      this.sensitiveStateRevision;

    if (
      !this.authenticatorUriMatchesSharedKey(
        authenticatorUri,
        sharedKey
      )
    ) {
      this.handleQrCodeFailure(
        sensitiveRevision
      );

      return;
    }

    this.qrCodeGenerating.set(true);

    try {
      const dataUrl = await this.generateQrCode(
        authenticatorUri
      );

      if (
        sensitiveRevision !==
          this.sensitiveStateRevision ||
        this.authenticatorSetup() === null ||
        this.challengeExpired()
      ) {
        return;
      }

      if (
        !dataUrl.startsWith(
          'data:image/png;base64,'
        )
      ) {
        this.handleQrCodeFailure(
          sensitiveRevision
        );

        return;
      }

      this.qrCodeDataUrl.set(dataUrl);
    } catch {
      this.handleQrCodeFailure(
        sensitiveRevision
      );
    } finally {
      if (
        sensitiveRevision ===
        this.sensitiveStateRevision
      ) {
        this.qrCodeGenerating.set(false);
      }
    }
  }

  private authenticatorUriMatchesSharedKey(
    authenticatorUri: string,
    sharedKey: string
  ): boolean {
    if (
      authenticatorUri.length === 0 ||
      authenticatorUri.length > 4096
    ) {
      return false;
    }

    try {
      const parsedUri = new URL(
        authenticatorUri
      );

      const uriSecret =
        parsedUri.searchParams.get('secret');

      return (
        parsedUri.protocol === 'otpauth:' &&
        parsedUri.hostname === 'totp' &&
        parsedUri.pathname.length > 1 &&
        parsedUri.hash.length === 0 &&
        uriSecret !== null &&
        this.normalizeSharedKey(uriSecret) ===
          this.normalizeSharedKey(sharedKey)
      );
    } catch {
      return false;
    }
  }

  private normalizeSharedKey(
    sharedKey: string
  ): string {
    return sharedKey
      .replace(/[\s-]/g, '')
      .toUpperCase();
  }

  private handleQrCodeFailure(
    sensitiveRevision: number
  ): void {
    if (
      sensitiveRevision !==
        this.sensitiveStateRevision ||
      this.authenticatorSetup() === null ||
      this.challengeExpired()
    ) {
      return;
    }

    this.qrCodeDataUrl.set(null);
    this.qrCodeGenerating.set(false);
    this.sharedKeyVisible.set(true);

    this.qrCodeError.set(
      'No fue posible generar el código QR. Usa la clave manual para configurar Authenticator.'
    );
  }

  private handleClipboardFailure(
    sensitiveRevision: number
  ): void {
    if (
      sensitiveRevision !==
        this.sensitiveStateRevision ||
      this.authenticatorSetup() === null ||
      this.challengeExpired()
    ) {
      return;
    }

    this.sharedKeyVisible.set(true);
    this.copyStatus.set('failed');
  }

  private startChallengeExpiration(
    expiresAtUtc: string
  ): boolean {
    this.clearChallengeExpirationTimer();

    const expiresAtEpochMilliseconds =
      Date.parse(expiresAtUtc);

    const remainingMilliseconds =
      expiresAtEpochMilliseconds - Date.now();

    if (
      Number.isNaN(expiresAtEpochMilliseconds) ||
      remainingMilliseconds <= 0
    ) {
      this.expireChallenge();
      return false;
    }

    this.challengeExpiresAtUtc.set(
      expiresAtUtc
    );

    this.challengeExpirationTimer = setTimeout(
      () => this.expireChallenge(),
      remainingMilliseconds
    );

    return true;
  }

  private expireChallenge(): void {
    this.clearChallengeState();
    this.challengeExpired.set(true);
  }

  private clearChallengeState(): void {
    this.challengeRevision++;

    this.clearChallengeExpirationTimer();

    this.challengeToken = null;
    this.challengeExpiresAtUtc.set(null);

    this.mfaForm.reset();

    this.clearAuthenticatorSecrets();
  }

  private clearChallengeExpirationTimer(): void {
    if (this.challengeExpirationTimer === null) {
      return;
    }

    clearTimeout(this.challengeExpirationTimer);
    this.challengeExpirationTimer = null;
  }

  private clearAuthenticatorSecrets(): void {
    this.sensitiveStateRevision++;

    this.authenticatorSetup.set(null);
    this.qrCodeDataUrl.set(null);
    this.qrCodeGenerating.set(false);
    this.qrCodeError.set(null);
    this.sharedKeyVisible.set(false);
    this.copyStatus.set('idle');
  }

  private beginRequest(): void {
    this.error.set(null);
    this.busy.set(true);
  }
}
