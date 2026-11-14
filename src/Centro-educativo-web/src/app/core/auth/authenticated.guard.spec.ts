
import {
  provideHttpClient
} from '@angular/common/http';

import {
  HttpTestingController,
  provideHttpClientTesting
} from '@angular/common/http/testing';

import { TestBed } from '@angular/core/testing';

import {
  ActivatedRouteSnapshot,
  Router,
  RouterStateSnapshot,
  UrlTree,
  provideRouter
} from '@angular/router';

import {
  Observable,
  firstValueFrom
} from 'rxjs';

import {
  AuthSessionService
} from './auth-session.service';

import {
  authenticatedGuard
} from './authenticated.guard';

import {
  SessionRecoveryService
} from './session-recovery.service';

describe('authenticatedGuard', () => {
  let session: AuthSessionService;
  let recovery: SessionRecoveryService;
  let router: Router;
  let httpTesting: HttpTestingController;

  const refreshUrl =
    '/api/authentication/session/refresh';

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    session = TestBed.inject(AuthSessionService);

    recovery = TestBed.inject(
      SessionRecoveryService
    );

    router = TestBed.inject(Router);

    httpTesting = TestBed.inject(
      HttpTestingController
    );
  });

  afterEach(() => {
    httpTesting.verify();
    session.clear();
  });

  it(
    'should allow an authenticated user',
    async () => {
      session.setAuthentication(validTokenResponse());

      const decision = await runGuard();

      expect(decision).toBe(true);

      httpTesting.expectNone(refreshUrl);
    }
  );

  it(
    'should redirect an unauthenticated user to login',
    async () => {
      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(refreshUrl);

      expect(request.request.method).toBe('POST');
      expect(request.request.withCredentials).toBe(true);

      expect(
        request.request.headers.get(
          'X-Centro-Session-Request'
        )
      ).toBe('1');

      request.flush(
        { title: 'Unauthorized' },
        {
          status: 401,
          statusText: 'Unauthorized'
        }
      );

      const decision = await decisionPromise;

      expect(decision instanceof UrlTree).toBe(true);

      expect(
        router.serializeUrl(decision as UrlTree)
      ).toBe('/login');

      expect(session.isAuthenticated()).toBe(false);
      expect(recovery.recoveryIssue()).toBeNull();
    }
  );

  it(
    'should recover the session after F5',
    async () => {
      expect(session.isAuthenticated()).toBe(false);

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(validTokenResponse());

      const decision = await decisionPromise;

      expect(decision).toBe(true);
      expect(session.isAuthenticated()).toBe(true);

      expect(session.getAccessToken()).toBe(
        'guard-test-access-token'
      );
    }
  );

  it(
    'should redirect to unavailable page on HTTP 429',
    async () => {
      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(
        { title: 'Too Many Requests' },
        {
          status: 429,
          statusText: 'Too Many Requests',
          headers: {
            'Retry-After': '60'
          }
        }
      );

      const decision = await decisionPromise;

      expect(decision instanceof UrlTree).toBe(true);

      const redirect = decision as UrlTree;

      expect(
        router.serializeUrl(redirect).split('?')[0]
      ).toBe('/session-unavailable');

      expect(
        redirect.queryParams['returnUrl']
      ).toBe('/dashboard');

      expect(
        recovery.recoveryIssue()
      ).toEqual({
        kind: 'rate-limited',
        retryAfterSeconds: 60
      });

      expect(session.isAuthenticated()).toBe(false);
    }
  );

  it(
    'should redirect to unavailable page on HTTP 503',
    async () => {
      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(refreshUrl);

      request.flush(
        { title: 'Service Unavailable' },
        {
          status: 503,
          statusText: 'Service Unavailable'
        }
      );

      const decision = await decisionPromise;

      expect(decision instanceof UrlTree).toBe(true);

      const redirect = decision as UrlTree;

      expect(
        router.serializeUrl(redirect).split('?')[0]
      ).toBe('/session-unavailable');

      expect(
        redirect.queryParams['returnUrl']
      ).toBe('/dashboard');

      expect(
        recovery.recoveryIssue()
      ).toEqual({
        kind: 'temporarily-unavailable',
        retryAfterSeconds: null
      });

      expect(session.isAuthenticated()).toBe(false);
    }
  );

  function runGuard(): Promise<boolean | UrlTree> {
    const result = TestBed.runInInjectionContext(() =>
      authenticatedGuard(
        {} as ActivatedRouteSnapshot,
        {} as RouterStateSnapshot
      )
    );

    return firstValueFrom(
      result as Observable<boolean | UrlTree>
    );
  }

  function validTokenResponse() {
    return {
      tokenType: 'Bearer',
      accessToken: 'guard-test-access-token',
      accessTokenExpiresAtUtc:
        new Date(
          Date.now() + 10 * 60_000
        ).toISOString()
    };
  }
});
