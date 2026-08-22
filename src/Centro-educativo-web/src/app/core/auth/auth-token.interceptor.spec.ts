import {
  HttpClient,
  provideHttpClient,
  withInterceptors
} from '@angular/common/http';

import {
  HttpTestingController,
  provideHttpClientTesting
} from '@angular/common/http/testing';

import { TestBed } from '@angular/core/testing';

import {
  AuthSessionService
} from './auth-session.service';

import {
  authTokenInterceptor
} from './auth-token.interceptor';

describe('authTokenInterceptor', () => {
  let httpClient: HttpClient;
  let httpTesting: HttpTestingController;
  let session: AuthSessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([
            authTokenInterceptor
          ])
        ),

        provideHttpClientTesting()
      ]
    });

    httpClient = TestBed.inject(HttpClient);

    httpTesting = TestBed.inject(
      HttpTestingController
    );

    session = TestBed.inject(
      AuthSessionService
    );
  });

  afterEach(() => {
    httpTesting.verify();
    session.clear();
  });

  it(
    'should add the access token to API requests',
    () => {
      authenticate();

      httpClient
        .get('/api/session')
        .subscribe();

      const request =
        httpTesting.expectOne('/api/session');

      expect(
        request.request.headers.get(
          'Authorization'
        )
      ).toBe('Bearer interceptor-test-token');

      request.flush({});
    }
  );

  it(
    'should not add a token to authentication requests',
    () => {
      authenticate();

      httpClient
        .post(
          '/api/authentication/password',
          {}
        )
        .subscribe();

      const request =
        httpTesting.expectOne(
          '/api/authentication/password'
        );

      expect(
        request.request.headers.has(
          'Authorization'
        )
      ).toBe(false);

      request.flush({});
    }
  );

  it(
    'should not add a token to external requests',
    () => {
      authenticate();

      const url =
        'https://example.test/resource';

      httpClient.get(url).subscribe();

      const request =
        httpTesting.expectOne(url);

      expect(
        request.request.headers.has(
          'Authorization'
        )
      ).toBe(false);

      request.flush({});
    }
  );

  it(
    'should preserve an existing authorization header',
    () => {
      authenticate();

      httpClient
        .get('/api/session', {
          headers: {
            Authorization:
              'Bearer existing-token'
          }
        })
        .subscribe();

      const request =
        httpTesting.expectOne('/api/session');

      expect(
        request.request.headers.get(
          'Authorization'
        )
      ).toBe('Bearer existing-token');

      request.flush({});
    }
  );

  it(
    'should continue without authorization when unauthenticated',
    () => {
      httpClient
        .get('/api/session')
        .subscribe();

      const request =
        httpTesting.expectOne('/api/session');

      expect(
        request.request.headers.has(
          'Authorization'
        )
      ).toBe(false);

      request.flush({});
    }
  );

  function authenticate(): void {
    session.setAuthentication({
      tokenType: 'Bearer',
      accessToken:
        'interceptor-test-token',

      accessTokenExpiresAtUtc:
        new Date(
          Date.now() + 10 * 60_000
        ).toISOString(),

      refreshToken:
        'interceptor-refresh-token',

      refreshTokenExpiresAtUtc:
        new Date(
          Date.now() + 7 * 24 * 60 * 60_000
        ).toISOString()
    });
  }
});