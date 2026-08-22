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
  SessionApiService
} from './session-api.service';

import {
  CurrentSessionResponse
} from './session.models';

describe('SessionApiService', () => {
  let service: SessionApiService;
  let httpTesting: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    service = TestBed.inject(
      SessionApiService
    );

    httpTesting = TestBed.inject(
      HttpTestingController
    );
  });

  afterEach(() => {
    httpTesting.verify();
  });

  it(
    'should request the current authenticated session',
    () => {
      const expected:
        CurrentSessionResponse = {
          authenticated: true,
          userId:
            '00000000-0000-0000-0000-000000000001',
          userName: 'administrador.inicial',
          roles: ['Administrador'],
          authenticationMethods: ['mfa'],
          correlationId:
            'session-correlation-test'
        };

      let received:
        CurrentSessionResponse | undefined;

      service
        .getCurrentSession()
        .subscribe(response => {
          received = response;
        });

      const request =
        httpTesting.expectOne(
          '/api/session'
        );

      expect(request.request.method)
        .toBe('GET');

      request.flush(expected);

      expect(received).toEqual(expected);
    }
  );
});