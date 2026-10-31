import {
  Component
} from '@angular/core';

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

import { afterEach, vi } from 'vitest';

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

import {
  AUTHENTICATOR_CLIPBOARD,
  AUTHENTICATOR_QR_CODE_GENERATOR,
  LoginPage
} from './login-page';

import {
  provideRouter
} from '@angular/router';

const sharedKey =
  'TESTSHAREDKEY123456';

const authenticatorUri =
  'otpauth://totp/CentroEducativo:maestro.prueba' +
  '?secret=TESTSHAREDKEY123456' +
  '&issuer=CentroEducativo';

@Component({
  standalone: true,
  template: ''
})
class DashboardTestPage {}

describe('LoginPage', () => {
  let fixture: ComponentFixture<LoginPage>;
  let component: LoginPage;

  let authenticationApi:
    AuthenticationApiStub;

  let session:
    AuthSessionStub;

  let qrCodeGenerator:
    AuthenticatorQrCodeGeneratorStub;

  let clipboard:
    AuthenticatorClipboardStub;

  beforeEach(async () => {
    authenticationApi =
      new AuthenticationApiStub();

    session =
      new AuthSessionStub();

    qrCodeGenerator =
      new AuthenticatorQrCodeGeneratorStub();

    clipboard =
      new AuthenticatorClipboardStub();

    await TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [
        provideRouter([
          {
            path: 'dashboard',
            component: DashboardTestPage
          }
        ]),

        {
          provide:
            AuthenticationApiService,
          useValue: authenticationApi
        },

        {
          provide:
            AuthSessionService,
          useValue: session
        },

        {
          provide:
            AUTHENTICATOR_QR_CODE_GENERATOR,
          useValue: (
            value: string
          ) => qrCodeGenerator.generate(value)
        },

        {
          provide:
            AUTHENTICATOR_CLIPBOARD,
          useValue: clipboard
        }
      ]
    }).compileComponents();

    fixture =
      TestBed.createComponent(LoginPage);

    component =
      fixture.componentInstance;

    fixture.detectChanges();
  });

  afterEach(() => {
    vi.useRealTimers();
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

      expect(
        component.passwordForm.controls.password.value
      ).toBe('');

      expect(component.busy())
        .toBe(false);
    }
  );

  it(
    'should generate the QR locally and keep the key hidden',
    async () => {
      await prepareValidAuthenticator();

      expect(
        authenticationApi.setupCalls
      ).toBe(1);

      expect(qrCodeGenerator.values)
        .toEqual([authenticatorUri]);

      expect(component.qrCodeDataUrl())
        .toBe(qrCodeGenerator.dataUrl);

      expect(component.sharedKeyVisible())
        .toBe(false);

      const element =
        fixture.nativeElement as HTMLElement;

      expect(element.textContent)
        .not.toContain(sharedKey);

      expect(element.innerHTML)
        .not.toContain('otpauth://');
    }
  );

  it(
    'should show and hide the manual shared key',
    async () => {
      await prepareValidAuthenticator();

      component.toggleSharedKeyVisibility();
      fixture.detectChanges();

      expect(component.sharedKeyVisible())
        .toBe(true);

      expect(
        fixture.nativeElement.textContent
      ).toContain(sharedKey);

      component.toggleSharedKeyVisibility();
      fixture.detectChanges();

      expect(component.sharedKeyVisible())
        .toBe(false);

      expect(
        fixture.nativeElement.textContent
      ).not.toContain(sharedKey);
    }
  );

  it(
    'should copy the shared key only after an explicit action',
    async () => {
      await prepareValidAuthenticator();

      expect(clipboard.writeCalls)
        .toBe(0);

      await component.copySharedKey();

      expect(clipboard.writeCalls)
        .toBe(1);

      expect(clipboard.lastValue)
        .toBe(sharedKey);

      expect(component.copyStatus())
        .toBe('copied');

      expect(component.sharedKeyVisible())
        .toBe(false);
    }
  );

  it(
    'should reveal the key when clipboard access fails',
    async () => {
      clipboard.shouldFail = true;

      await prepareValidAuthenticator();
      await component.copySharedKey();

      expect(component.copyStatus())
        .toBe('failed');

      expect(component.sharedKeyVisible())
        .toBe(true);
    }
  );

  it(
    'should keep the manual option when QR generation fails',
    async () => {
      qrCodeGenerator.shouldFail = true;

      await prepareValidAuthenticator();

      expect(component.qrCodeDataUrl())
        .toBeNull();

      expect(component.qrCodeError())
        .not.toBeNull();

      expect(component.sharedKeyVisible())
        .toBe(true);
    }
  );

  it(
    'should clear setup secrets when the challenge expires',
    async () => {
      vi.useFakeTimers();

      configureSetupChallenge(5);

      submitValidPassword();
      component.prepareAuthenticator();

      await Promise.resolve();

      expect(component.authenticatorSetup())
        .not.toBeNull();

      vi.advanceTimersByTime(
        5 * 60_000 + 1
      );

      fixture.detectChanges();

      expect(component.challengeExpired())
        .toBe(true);

      expect(component.authenticatorSetup())
        .toBeNull();

      expect(component.qrCodeDataUrl())
        .toBeNull();

      expect(component.challengeExpiresAtUtc())
        .toBeNull();

      expect(
        fixture.nativeElement.textContent
      ).toContain(
        'El desafío de autenticación venció.'
      );
    }
  );

  it(
    'should clear setup secrets when the page is abandoned',
    async () => {
      await prepareValidAuthenticator();

      component.handlePageHide();

      expect(component.challengeExpired())
        .toBe(true);

      expect(component.authenticatorSetup())
        .toBeNull();

      expect(component.qrCodeDataUrl())
        .toBeNull();

      expect(component.copyStatus())
        .toBe('idle');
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

  it(
    'should remove authenticator secrets after setup MFA succeeds',
    async () => {
      await prepareValidAuthenticator();

      component.mfaForm.controls.code
        .setValue('123456');

      component.submitMfa();

      expect(component.step())
        .toBe('authenticated');

      expect(component.authenticatorSetup())
        .toBeNull();

      expect(component.qrCodeDataUrl())
        .toBeNull();

      expect(component.sharedKeyVisible())
        .toBe(false);
    }
  );

  function submitValidPassword(): void {
    component.passwordForm.setValue({
      userName: 'maestro.prueba',
      password: 'ValidPassword123!'
    });

    component.submitPassword();
  }

  function configureSetupChallenge(
    expirationMinutes = 5
  ): void {
    authenticationApi.passwordResponse =
      of({
        challengePurpose:
          'setupAuthenticator',

        challengeToken:
          'setup-challenge-token',

        challengeExpiresAtUtc:
          futureDate(expirationMinutes)
      });

    authenticationApi.setupResponse =
      of({
        sharedKey,
        authenticatorUri,
        challengeExpiresAtUtc:
          futureDate(expirationMinutes)
      });
  }

  async function prepareValidAuthenticator(): Promise<void> {
    configureSetupChallenge();

    submitValidPassword();

    expect(component.step())
      .toBe('setupAuthenticator');

    component.prepareAuthenticator();

    await Promise.resolve();

    fixture.detectChanges();

    expect(
      component.authenticatorSetup()
        ?.sharedKey
    ).toBe(sharedKey);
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
        sharedKey,
        authenticatorUri,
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

class AuthenticatorQrCodeGeneratorStub {
  readonly values: string[] = [];

  readonly dataUrl =
    'data:image/png;base64,QR-CODE-FOR-TEST';

  shouldFail = false;

  generate(value: string): Promise<string> {
    this.values.push(value);

    if (this.shouldFail) {
      return Promise.reject(
        new Error('QR generation failed')
      );
    }

    return Promise.resolve(this.dataUrl);
  }
}

class AuthenticatorClipboardStub {
  writeCalls = 0;
  lastValue: string | null = null;
  shouldFail = false;

  writeText(value: string): Promise<void> {
    this.writeCalls++;

    if (this.shouldFail) {
      return Promise.reject(
        new Error('Clipboard unavailable')
      );
    }

    this.lastValue = value;

    return Promise.resolve();
  }
}

function futureDate(
  minutes: number
): string {
  return new Date(
    Date.now() + minutes * 60_000
  ).toISOString();
}
