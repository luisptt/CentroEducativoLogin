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
  firstValueFrom
} from 'rxjs';

import {
  vi
} from 'vitest';

import {
  AuthSessionService
} from './auth-session.service';

import {
  SessionRecoveryService
} from './session-recovery.service';

describe('SessionRecoveryService', () => {

  let recovery: SessionRecoveryService;
  let session: AuthSessionService;
  let httpTesting: HttpTestingController;

  const refreshUrl =
    '/api/authentication/session/refresh';

  beforeEach(() => {

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    recovery = TestBed.inject(
      SessionRecoveryService
    );

    session = TestBed.inject(
      AuthSessionService
    );

    httpTesting = TestBed.inject(
      HttpTestingController
    );
  });

  afterEach(() => {
    httpTesting.verify();
    session.clear();
    vi.restoreAllMocks();
  });

  it(
    'should reuse an existing valid access token',
    async () => {

      session.setAuthentication(
        validTokenResponse()
      );

      const result = await firstValueFrom(
        recovery.ensureAuthenticated()
      );

      expect(result).toBe(true);

      httpTesting.expectNone(refreshUrl);

      expect(
        recovery.recoveryIssue()
      ).toBeNull();
    }
  );

  it(
    'should restore the session when refresh returns 200',
    async () => {

      const resultPromise = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const request =
        httpTesting.expectOne(refreshUrl);

      expect(
        request.request.method
      ).toBe('POST');

      expect(
        request.request.withCredentials
      ).toBe(true);

      expect(
        request.request.headers.get(
          'X-Centro-Session-Request'
        )
      ).toBe('1');

      request.flush(
        validTokenResponse()
      );

      const result = await resultPromise;

      expect(result).toBe(true);

      expect(
        session.isAuthenticated()
      ).toBe(true);

      expect(
        recovery.recoveryIssue()
      ).toBeNull();
    }
  );

  it(
    'should reject an invalid session when refresh returns 401',
    async () => {

      const resultPromise = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(
        {
          title: 'Unauthorized'
        },
        {
          status: 401,
          statusText: 'Unauthorized'
        }
      );

      const result = await resultPromise;

      expect(result).toBe(false);

      expect(
        session.isAuthenticated()
      ).toBe(false);

      expect(
        recovery.recoveryIssue()
      ).toBeNull();
    }
  );

  it(
    'should handle HTTP 429 as a temporary rate limit',
    async () => {

      const resultPromise = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(
        {
          title: 'Too Many Requests'
        },
        {
          status: 429,
          statusText: 'Too Many Requests',
          headers: {
            'Retry-After': '45'
          }
        }
      );

      const result = await resultPromise;

      expect(result).toBe(false);

      expect(
        recovery.recoveryIssue()
      ).toEqual({
        kind: 'rate-limited',
        retryAfterSeconds: 45
      });

      expect(
        session.isAuthenticated()
      ).toBe(false);
    }
  );

  it(
    'should handle HTTP 503 as temporary unavailability',
    async () => {

      const resultPromise = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(
        {
          title: 'Service Unavailable'
        },
        {
          status: 503,
          statusText: 'Service Unavailable'
        }
      );

      const result = await resultPromise;

      expect(result).toBe(false);

      expect(
        recovery.recoveryIssue()
      ).toEqual({
        kind: 'temporarily-unavailable',
        retryAfterSeconds: null
      });
    }
  );

  it(
    'should share one refresh request between concurrent callers',
    async () => {

      const first = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const second = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const requests =
        httpTesting.match(refreshUrl);

      expect(requests.length).toBe(1);

      requests[0].flush(
        validTokenResponse()
      );

      const results = await Promise.all([
        first,
        second
      ]);

      expect(results).toEqual([
        true,
        true
      ]);

      expect(
        session.isAuthenticated()
      ).toBe(true);
    }
  );

  it(
    'should block another refresh request while Retry-After is active',
    async () => {

      const now = 1_800_000_000_000;
      vi.spyOn(Date, 'now').mockReturnValue(now);

      const firstResult = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const request = httpTesting.expectOne(refreshUrl);

      request.flush(
        { title: 'Too Many Requests' },
        {
          status: 429,
          statusText: 'Too Many Requests',
          headers: {
            'Retry-After': '45'
          }
        }
      );

      expect(await firstResult).toBe(false);

      expect(
        recovery.retryNotBeforeEpochMs()
      ).toBe(now + 45_000);

      const secondResult = await firstValueFrom(
        recovery.ensureAuthenticated()
      );

      expect(secondResult).toBe(false);
      httpTesting.expectNone(refreshUrl);

      expect(
        recovery.recoveryIssue()?.kind
      ).toBe('rate-limited');
    }
  );

  it(
    'should allow a new refresh request after Retry-After expires',
    async () => {

      const now = 1_800_000_000_000;
      const dateNowSpy = vi.spyOn(Date, 'now')
        .mockReturnValue(now);

      const firstResult = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const initialRequest =
        httpTesting.expectOne(refreshUrl);

      initialRequest.flush(
        { title: 'Too Many Requests' },
        {
          status: 429,
          statusText: 'Too Many Requests',
          headers: {
            'Retry-After': '3'
          }
        }
      );

      expect(await firstResult).toBe(false);

      // Simular el paso del tiempo sin esperar realmente.
      dateNowSpy.mockReturnValue(now + 3_001);

      const nextResult = firstValueFrom(
        recovery.ensureAuthenticated()
      );

      const nextRequest =
        httpTesting.expectOne(refreshUrl);

      nextRequest.flush(validTokenResponse());

      expect(await nextResult).toBe(true);

      expect(session.isAuthenticated()).toBe(true);
      expect(recovery.recoveryIssue()).toBeNull();
      expect(recovery.retryNotBeforeEpochMs()).toBeNull();
    }
  );

  function validTokenResponse() {
    return {
      tokenType: 'Bearer',
      accessToken: 'recovery-test-access-token',
      accessTokenExpiresAtUtc:
        new Date(
          Date.now() + 10 * 60_000
        ).toISOString()
    };
  }
});
