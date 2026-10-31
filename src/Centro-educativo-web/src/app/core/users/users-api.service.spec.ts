import {
  provideHttpClient
} from '@angular/common/http';

import {
  HttpTestingController,
  provideHttpClientTesting
} from '@angular/common/http/testing';

import {
  TestBed
} from '@angular/core/testing';

import {
  RegisterUserResponse
} from './user-registration.models';

import {
  UsersApiService
} from './users-api.service';

describe('UsersApiService', () => {
  let service: UsersApiService;
  let httpTesting: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    service = TestBed.inject(
      UsersApiService
    );

    httpTesting = TestBed.inject(
      HttpTestingController
    );
  });

  afterEach(() => {
    httpTesting.verify();
  });

  it(
    'should send an administrative multipart registration',
    () => {
      const document = new File(
        ['%PDF-1.7 test'],
        'identificacion.pdf',
        {
          type: 'application/pdf'
        }
      );

      let received:
        RegisterUserResponse | undefined;

      service.register({
        nombres: 'Ana María',
        apellidos: 'López Pérez',
        userName: 'ana.prueba',
        phoneNumber: '55555555',
        email: 'maestro.prueba@example.com',
        password: 'ValidPassword123!',
        passwordConfirmation:
          'ValidPassword123!',
        role: 'Maestro',
        document
      }).subscribe(response => {
        received = response;
      });

      const request =
        httpTesting.expectOne(
          '/api/users'
        );

      expect(request.request.method)
        .toBe('POST');

      expect(
        request.request.headers.has(
          'Content-Type'
        )
      ).toBe(false);

      const body =
        request.request.body as FormData;

      expect(body.get('Nombres'))
        .toBe('Ana María');

      expect(body.get('Apellidos'))
        .toBe('López Pérez');

      expect(body.get('UserName'))
        .toBe('ana.prueba');

      expect(body.get('PhoneNumber'))
        .toBe('55555555');

      expect(body.get('Password'))
        .toBe('ValidPassword123!');

      expect(
        body.get('PasswordConfirmation')
      ).toBe('ValidPassword123!');

      expect(body.get('Role'))
        .toBe('Maestro');

      const uploadedDocument =
        body.get('Document');

      expect(uploadedDocument)
        .toBeInstanceOf(File);

      expect(
        (uploadedDocument as File).name
      ).toBe('identificacion.pdf');

      request.flush(
        {
          userId:
            '00000000-0000-0000-0000-000000000002'
        },
        {
          status: 201,
          statusText: 'Created'
        }
      );

      expect(received?.userId)
        .toBe(
          '00000000-0000-0000-0000-000000000002'
        );
    }
  );
});