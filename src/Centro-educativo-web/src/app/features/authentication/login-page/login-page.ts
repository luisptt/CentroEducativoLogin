import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import {
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  Validators
} from '@angular/forms';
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

import {
  RouterLink
} from '@angular/router';

type LoginStep =
  | 'password'
  | AuthenticationChallengePurpose
  | 'authenticated';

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
export class LoginPage {
  private readonly authenticationApi =
    inject(AuthenticationApiService);

  private readonly session =
    inject(AuthSessionService);

  readonly step = signal<LoginStep>('password');
  readonly busy = signal(false);
  readonly error = signal<ApiError | null>(null);

  readonly challengeExpiresAtUtc =
    signal<string | null>(null);

  readonly authenticatorSetup =
    signal<AuthenticatorSetupResponse | null>(null);

  private challengeToken: string | null = null;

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

  submitPassword(): void {
    if (this.busy()) {
      return;
    }

    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }

    this.beginRequest();
    this.session.clear();

    this.authenticationApi
      .passwordLogin(
        this.passwordForm.getRawValue()
      )
      .pipe(
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
          this.challengeToken =
            response.challengeToken;

          this.challengeExpiresAtUtc.set(
            response.challengeExpiresAtUtc
          );

          this.authenticatorSetup.set(null);
          this.mfaForm.reset();

          this.step.set(
            response.challengePurpose
          );
        },

        error: requestError => {
          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  prepareAuthenticator(): void {
    if (
      this.busy() ||
      this.challengeToken === null
    ) {
      return;
    }

    this.beginRequest();

    this.authenticationApi
      .setupAuthenticator({
        challengeToken: this.challengeToken
      })
      .pipe(
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
          this.authenticatorSetup.set(response);

          this.challengeExpiresAtUtc.set(
            response.challengeExpiresAtUtc
          );
        },

        error: requestError => {
          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  submitMfa(): void {
    if (this.busy()) {
      return;
    }

    if (
      this.mfaForm.invalid ||
      this.challengeToken === null
    ) {
      this.mfaForm.markAllAsTouched();
      return;
    }

    this.beginRequest();

    this.authenticationApi
      .verifyMfa({
        challengeToken: this.challengeToken,
        code:
          this.mfaForm.controls.code.value.trim()
      })
      .pipe(
        finalize(() => this.busy.set(false))
      )
      .subscribe({
        next: response => {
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

          this.mfaForm.reset();
          this.challengeToken = null;

          this.authenticatorSetup.set(null);
          this.challengeExpiresAtUtc.set(null);
          this.step.set('authenticated');
        },

        error: requestError => {
          this.error.set(
            mapApiError(requestError)
          );
        }
      });
  }

  restart(): void {
    this.session.clear();

    this.passwordForm.reset();
    this.mfaForm.reset();

    this.challengeToken = null;

    this.authenticatorSetup.set(null);
    this.challengeExpiresAtUtc.set(null);
    this.error.set(null);
    this.step.set('password');
  }

  private beginRequest(): void {
    this.error.set(null);
    this.busy.set(true);
  }
}