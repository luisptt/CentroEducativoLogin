import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  ComponentFixture,
  TestBed
} from '@angular/core/testing';

import {
  Router
} from '@angular/router';

import {
  Observable,
  of,
  throwError
} from 'rxjs';

import {
  AuthSessionService
} from '../../../core/auth/auth-session.service';

import {
  SessionApiService
} from '../../../core/session/session-api.service';

import {
  CurrentSessionResponse
} from '../../../core/session/session.models';

import {
  RegisterUserResponse
} from '../../../core/users/user-registration.models';

import {
  UsersApiService
} from '../../../core/users/users-api.service';

import {
  UserRegistrationPage
} from './user-registration-page';

describe('UserRegistrationPage', () => {
  let fixture:
    ComponentFixture<UserRegistrationPage>;

  let component:
    UserRegistrationPage;

  let sessionApi:
    SessionApiStub;

  let usersApi:
    UsersApiStub;

  let authSession:
    AuthSessionStub;

  let router:
    RouterStub;

  beforeEach(async () => {
    sessionApi = new SessionApiStub();
    usersApi = new UsersApiStub();
    authSession = new AuthSessionStub();
    router = new RouterStub();

    await TestBed.configureTestingModule({
      imports: [
        UserRegistrationPage
      ],
      providers: [
        {
          provide:
            SessionApiService,
          useValue:
            sessionApi
        },
        {
          provide:
            UsersApiService,
          useValue:
            usersApi
        },
        {
          provide:
            AuthSessionService,
          useValue:
            authSession
        },
        {
          provide:
            Router,
          useValue:
            router
        }
      ]
    }).compileComponents();
  });

  it(
    'should load an administrator session',
    () => {
      createComponent();

      expect(sessionApi.calls)
        .toBe(1);

      expect(component.isAdministrator())
        .toBe(true);

      expect(component.sessionLoading())
        .toBe(false);

      fixture.detectChanges();

      const element =
        fixture.nativeElement as HTMLElement;

      expect(element.textContent)
        .toContain('Crear un usuario');

      expect(element.textContent)
        .toContain('Correo electrónico');

      expect(
        element.querySelector('form')
      ).not.toBeNull();
    }
  );

  it(
    'should deny the form to a non-administrator',
    () => {
      sessionApi.response =
        of({
          authenticated: true,
          userId:
            'maestro-user-id',
          userName:
            'maestro.prueba',
          roles: [
            'Maestro'
          ],
          authenticationMethods: [
            'mfa'
          ],
          correlationId:
            'maestro-session-correlation'
        });

      createComponent();

      expect(component.isAdministrator())
        .toBe(false);

      fixture.detectChanges();

      const element =
        fixture.nativeElement as HTMLElement;

      expect(element.textContent)
        .toContain('Acceso denegado');

      expect(
        element.querySelector('form')
      ).toBeNull();
    }
  );

  it(
    'should not call the API with an invalid form',
    () => {
      createComponent();

      component.register();

      expect(usersApi.registerCalls)
        .toBe(0);

      expect(
        component.registrationForm.touched
      ).toBe(true);
    }
  );

  it(
    'should require an identification document',
    () => {
      createComponent();

      fillValidForm();

      component.register();

      expect(usersApi.registerCalls)
        .toBe(0);

      expect(component.documentError())
        .toBe(
          'Selecciona un documento PDF o JPEG.'
        );
    }
  );

  it(
    'should reject an unsupported document',
    () => {
      createComponent();

      const invalidDocument =
        new File(
          [
            'invalid document'
          ],
          'documento.txt',
          {
            type: 'text/plain'
          }
        );

      selectDocument(invalidDocument);

      expect(component.selectedDocument())
        .toBeNull();

      expect(component.documentError())
        .toBe(
          'Solo se permiten documentos PDF o JPEG.'
        );
    }
  );

  it(
    'should register a user with a valid PDF',
    () => {
      createComponent();

      fillValidForm();

      const validDocument =
        createValidPdf();

      selectDocument(validDocument);

      component.register();

      expect(usersApi.registerCalls)
        .toBe(1);

      expect(
        usersApi.lastRequest?.userName
      ).toBe('director.web.prueba');

      expect(
        usersApi.lastRequest?.role
      ).toBe('Director');

      expect(
        usersApi.lastRequest?.document
      ).toBe(validDocument);

      expect(
        component.registrationResult()
          ?.userId
      ).toBe(
        'registered-user-id'
      );

      expect(component.selectedDocument())
        .toBeNull();

      expect(
        component.registrationForm
          .controls.userName.value
      ).toBe('');

      expect(component.submitting())
        .toBe(false);
    }
  );

  it(
    'should clear the session after a 401 registration error',
    () => {
      usersApi.response =
        throwError(() =>
          new HttpErrorResponse({
            status: 401,
            error: {
              title:
                'La sesión no es válida.',
              status: 401,
              code:
                'Authentication.Required',
              correlationId:
                'registration-401-correlation'
            }
          })
        );

      createComponent();

      fillValidForm();
      selectDocument(createValidPdf());

      component.register();

      expect(component.error()?.status)
        .toBe(401);

      expect(authSession.clearCalls)
        .toBe(1);

      expect(router.lastUrl)
        .toBe('/login');

      expect(component.submitting())
        .toBe(false);
    }
  );

  it(
    'should redirect after a 401 session error',
    () => {
      sessionApi.response =
        throwError(() =>
          new HttpErrorResponse({
            status: 401,
            error: {
              title:
                'Se requiere autenticación.',
              status: 401,
              code:
                'Authentication.Required',
              correlationId:
                'session-401-correlation'
            }
          })
        );

      createComponent();

      expect(component.currentSession())
        .toBeNull();

      expect(component.error()?.status)
        .toBe(401);

      expect(authSession.clearCalls)
        .toBe(1);

      expect(router.lastUrl)
        .toBe('/login');

      expect(component.sessionLoading())
        .toBe(false);
    }
  );

  function createComponent(): void {
    fixture =
      TestBed.createComponent(
        UserRegistrationPage
      );

    component =
      fixture.componentInstance;

    fixture.detectChanges();
  }

  function fillValidForm(): void {
    component.registrationForm.setValue({
      nombres: 'Usuario',
      apellidos:'Director Prueba',
      userName:'director.web.prueba',
      phoneNumber:'55555555',
      email: 'director.prueba@example.com',
      password:'ValidPassword123!',
      passwordConfirmation:'ValidPassword123!',
      role:'Director'
    });
  }

  function createValidPdf(): File {
    return new File(
      [
        new Uint8Array([
          0x25,
          0x50,
          0x44,
          0x46
        ])
      ],
      'identificacion.pdf',
      {
        type:
          'application/pdf'
      }
    );
  }

  function selectDocument(
    file: File
  ): void {
    const input =
      window.document.createElement(
        'input'
      );

    input.type = 'file';

    const files = {
      0: file,
      length: 1,
      item: (
        index: number
      ): File | null =>
        index === 0
          ? file
          : null
    } as unknown as FileList;

    Object.defineProperty(
      input,
      'files',
      {
        configurable: true,
        value: files
      }
    );

    component.onDocumentSelected({
      target: input
    } as unknown as Event);
  }
});

class SessionApiStub {
  calls = 0;

  response:
    Observable<CurrentSessionResponse> =
      of({
        authenticated: true,
        userId:
          'administrator-user-id',
        userName:
          'administrador.inicial',
        roles: [
          'Administrador'
        ],
        authenticationMethods: [
          'mfa'
        ],
        correlationId:
          'administrator-session-correlation'
      });

  getCurrentSession():
    Observable<CurrentSessionResponse> {
    this.calls++;

    return this.response;
  }
}

interface CapturedRegistrationRequest {
  nombres: string;
  apellidos: string;
  userName: string;
  phoneNumber: string;
  password: string;
  passwordConfirmation: string;
  role: string;
  document: File;
}

class UsersApiStub {
  registerCalls = 0;

  lastRequest:
    CapturedRegistrationRequest | null =
      null;

  response:
    Observable<RegisterUserResponse> =
      of({
        userId:
          'registered-user-id'
      });

  register(
    request:
      CapturedRegistrationRequest
  ): Observable<RegisterUserResponse> {
    this.registerCalls++;

    this.lastRequest = request;

    return this.response;
  }
}

class AuthSessionStub {
  clearCalls = 0;

  clear(): void {
    this.clearCalls++;
  }
}

class RouterStub {
  lastUrl: string | null = null;

  navigateByUrl(
    url: string
  ): Promise<boolean> {
    this.lastUrl = url;

    return Promise.resolve(true);
  }
}