import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  ComponentFixture,
  TestBed
} from '@angular/core/testing';

import {
  Observable,
  of,
  throwError
} from 'rxjs';

import {
  AuthenticationTokenResponse,
  AuthenticatorSetupRequest,
  AuthenticatorSetupResponse,
  MfaVerificationRequest,
  PasswordLoginRequest,
  PasswordLoginResponse
} from '../../../core/auth/auth.models';

import {
  AuthenticationApiService
} from '../../../core/auth/authentication-api.service';

import {
  AuthSessionService
} from '../../../core/auth/auth-session.service';

import { LoginPage } from './login-page';

import {
  provideRouter
} from '@angular/router';

describe('LoginPage', () => {
  let fixture: ComponentFixture<LoginPage>;
  let component: LoginPage;

  let authenticationApi:
    AuthenticationApiStub;

  let session:
    AuthSessionStub;

  beforeEach(async () => {
    authenticationApi =
      new AuthenticationApiStub();

    session =
      new AuthSessionStub();

    await TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [
        provideRouter([]),

        {
          provide:
            AuthenticationApiService,
          useValue: authenticationApi
        },

        {
          provide:
            AuthSessionService,
          useValue: session
        }
      ]
    }).compileComponents();

    fixture =
      TestBed.createComponent(LoginPage);

    component =
      fixture.componentInstance;

    fixture.detectChanges();
  });

  it(
    'should not call the API with an invalid password form',
    () => {
      component.submitPassword();

      expect(
        authenticationApi.passwordLoginCalls
      ).toBe(0);

      expect(component.passwordForm.touched)
        .toBe(true);
    }
  );

  it(
    'should advance to authenticator verification',
    () => {
      submitValidPassword();

      expect(
        authenticationApi.passwordLoginCalls
      ).toBe(1);

      expect(component.step())
        .toBe('verifyAuthenticator');

      expect(component.busy())
        .toBe(false);
    }
  );

  it(
    'should prepare a new authenticator configuration',
    () => {
      authenticationApi.passwordResponse =
        of({
          challengePurpose:
            'setupAuthenticator',

          challengeToken:
            'setup-challenge-token',

          challengeExpiresAtUtc:
            futureDate(5)
        });

      submitValidPassword();

      expect(component.step())
        .toBe('setupAuthenticator');

      component.prepareAuthenticator();

      expect(
        authenticationApi.setupCalls
      ).toBe(1);

      expect(
        component.authenticatorSetup()
          ?.sharedKey
      ).toBe('TESTSHAREDKEY123456');
    }
  );

  it(
    'should display an authentication API error',
    () => {
      authenticationApi.passwordResponse =
        throwError(() =>
          new HttpErrorResponse({
            status: 401,
            error: {
              title:
                'No fue posible completar la autenticación.',
              code:
                'Authentication.Failed',
              correlationId:
                'login-page-correlation'
            }
          })
        );

      submitValidPassword();

      expect(component.error()?.status)
        .toBe(401);

      expect(component.error()?.correlationId)
        .toBe(
          'login-page-correlation'
        );

      expect(component.busy())
        .toBe(false);
    }
  );

  it(
    'should complete MFA without rendering tokens',
    () => {
      submitValidPassword();

      component.mfaForm.controls.code
        .setValue('123456');

      component.submitMfa();

      fixture.detectChanges();

      expect(session.setAuthenticationCalls)
        .toBe(1);

      expect(component.step())
        .toBe('authenticated');

      const element =
        fixture.nativeElement as HTMLElement;

      expect(element.textContent)
        .toContain(
          'Autenticación completada'
        );

      expect(element.textContent)
        .not.toContain(
          'access-token-for-page-test'
        );

      expect(element.textContent)
        .not.toContain(
          'refresh-token-for-page-test'
        );
    }
  );

  function submitValidPassword(): void {
    component.passwordForm.setValue({
      userName: 'maestro.prueba',
      password: 'ValidPassword123!'
    });

    component.submitPassword();
  }
});

class AuthenticationApiStub {
  passwordLoginCalls = 0;
  setupCalls = 0;
  verificationCalls = 0;

  passwordResponse:
    Observable<PasswordLoginResponse> =
      of({
        challengePurpose:
          'verifyAuthenticator',

        challengeToken:
          'verification-challenge-token',

        challengeExpiresAtUtc:
          futureDate(5)
      });

  setupResponse:
    Observable<AuthenticatorSetupResponse> =
      of({
        sharedKey:
          'TESTSHAREDKEY123456',

        authenticatorUri:
          'otpauth://totp/test',

        challengeExpiresAtUtc:
          futureDate(5)
      });

  verificationResponse:
    Observable<AuthenticationTokenResponse> =
      of({
        tokenType: 'Bearer',

        accessToken:
          'access-token-for-page-test',

        accessTokenExpiresAtUtc:
          futureDate(10),

        refreshToken:
          'refresh-token-for-page-test',

        refreshTokenExpiresAtUtc:
          futureDate(7 * 24 * 60)
      });

  passwordLogin(
    request: PasswordLoginRequest
  ): Observable<PasswordLoginResponse> {
    void request;

    this.passwordLoginCalls++;

    return this.passwordResponse;
  }

  setupAuthenticator(
    request: AuthenticatorSetupRequest
  ): Observable<AuthenticatorSetupResponse> {
    void request;

    this.setupCalls++;

    return this.setupResponse;
  }

  verifyMfa(
    request: MfaVerificationRequest
  ): Observable<AuthenticationTokenResponse> {
    void request;

    this.verificationCalls++;

    return this.verificationResponse;
  }
}

class AuthSessionStub {
  setAuthenticationCalls = 0;
  clearCalls = 0;

  lastAuthentication:
    AuthenticationTokenResponse | null =
      null;

  setAuthentication(
    response: AuthenticationTokenResponse
  ): void {
    this.setAuthenticationCalls++;

    this.lastAuthentication =
      response;
  }

  clear(): void {
    this.clearCalls++;
    this.lastAuthentication = null;
  }
}

function futureDate(
  minutes: number
): string {
  return new Date(
    Date.now() + minutes * 60_000
  ).toISOString();
}