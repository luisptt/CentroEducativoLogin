import {provideHttpClient} from '@angular/common/http';
import {HttpTestingController, provideHttpClientTesting} from '@angular/common/http/testing';
import {TestBed} from '@angular/core/testing';
import {ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter} from '@angular/router';
import {Observable, firstValueFrom} from 'rxjs';
import {AuthSessionService} from './auth-session.service';
import {roleGuard} from './role.guard';
import { vi } from 'vitest';
import { SessionRecoveryService } from './session-recovery.service';

describe('roleGuard', () => {

  let session: AuthSessionService;
  let router: Router;
  let httpTesting: HttpTestingController;

  const sessionUrl = '/api/session';

  const refreshUrl =
    '/api/authentication/session/refresh';

  const protectedUrl =
    '/reports/deactivated-users';

  beforeEach(() => {

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    });

    session = TestBed.inject(
      AuthSessionService
    );

    router = TestBed.inject(
      Router
    );

    httpTesting = TestBed.inject(
      HttpTestingController
    );
  });

  afterEach(() => {
    httpTesting.verify();
    session.clear();
  });

  it(
    'should allow the Administrator to access an administrative route',
    async () => {

      authenticate();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      expect(request.request.method).toBe('GET');

      request.flush({
        roles: ['Administrador']
      });

      const decision = await decisionPromise;

      expect(decision).toBe(true);
    }
  );

  it(
    'should deny administrative access to Maestro',
    async () => {

      authenticate();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      request.flush({
        roles: ['Maestro']
      });

      const decision = await decisionPromise;

      expectRedirect(
        decision,
        '/dashboard'
      );
    }
  );

  it(
    'should redirect to login when session API returns 401',
    async () => {

      authenticate();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      request.flush(
        {
          title: 'Unauthorized'
        },
        {
          status: 401,
          statusText: 'Unauthorized'
        }
      );

      const decision = await decisionPromise;

      expectRedirect(
        decision,
        '/login'
      );

      expect(
        session.isAuthenticated()
      ).toBe(false);
    }
  );

  it(
    'should redirect to unavailable page when session API returns 429',
    async () => {

      authenticate();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      request.flush(
        {
          title: 'Too Many Requests'
        },
        {
          status: 429,
          statusText: 'Too Many Requests'
        }
      );

      const decision = await decisionPromise;

      expectUnavailableRedirect(decision);
    }
  );

  it(
    'should redirect to unavailable page when session API returns 503',
    async () => {

      authenticate();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      request.flush(
        {
          title: 'Service Unavailable'
        },
        {
          status: 503,
          statusText: 'Service Unavailable'
        }
      );

      const decision = await decisionPromise;

      expectUnavailableRedirect(decision);
    }
  );

  it(
    'should redirect to login when session renewal returns 401',
    async () => {

      const decisionPromise = runGuard();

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

      const decision = await decisionPromise;

      expectRedirect(
        decision,
        '/login'
      );

      httpTesting.expectNone(sessionUrl);
    }
  );

  it(
    'should redirect to unavailable page when renewal returns 429',
    async () => {

      const decisionPromise = runGuard();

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
            'Retry-After': '60'
          }
        }
      );

      const decision = await decisionPromise;

      expectUnavailableRedirect(decision);

      httpTesting.expectNone(sessionUrl);
    }
  );

  it(
    'should check RBAC after successfully recovering the session',
    async () => {

      const decisionPromise = runGuard();

      const refreshRequest =
        httpTesting.expectOne(refreshUrl);

      refreshRequest.flush(
        validTokenResponse()
      );

      const sessionRequest =
        httpTesting.expectOne(sessionUrl);

      sessionRequest.flush({
        roles: ['Administrador']
      });

      const decision = await decisionPromise;

      expect(decision).toBe(true);

      expect(
        session.isAuthenticated()
      ).toBe(true);
    }
  );
  
  it(
    'should register Retry-After from the session API',
    async () => {

      authenticate();

      const startedAt = Date.now();

      const decisionPromise = runGuard();

      const request =
        httpTesting.expectOne(sessionUrl);

      request.flush(
        {
          title: 'Too Many Requests'
        },
        {
          status: 429,
          statusText: 'Too Many Requests',
          headers: {
            'Retry-After': '30'
          }
        }
      );

      const decision = await decisionPromise;

      expectUnavailableRedirect(decision);

      const recovery = TestBed.inject(
        SessionRecoveryService
      );

      expect(
        recovery.recoveryIssue()
      ).toEqual({
        kind: 'rate-limited',
        retryAfterSeconds: 30
      });

      const deadline =
        recovery.retryNotBeforeEpochMs();

      expect(deadline).not.toBeNull();

      expect(deadline!).toBeGreaterThanOrEqual(
        startedAt + 30_000
      );

      expect(deadline!).toBeLessThanOrEqual(
        Date.now() + 30_000
      );
    }
  );

  it(
    'should not repeat the session request before Retry-After expires',
    async () => {

      let currentTime = Date.now();

      const clock = vi.spyOn(
        Date,
        'now'
      ).mockImplementation(() => currentTime);

      try {
        authenticate();

        // Primera consulta: el servidor responde 429.
        const firstDecisionPromise = runGuard();

        const firstRequest =
          httpTesting.expectOne(sessionUrl);

        firstRequest.flush(
          {
            title: 'Too Many Requests'
          },
          {
            status: 429,
            statusText: 'Too Many Requests',
            headers: {
              'Retry-After': '30'
            }
          }
        );

        const firstDecision =
          await firstDecisionPromise;

        expectUnavailableRedirect(
          firstDecision
        );

        // Segundo intento, antes de 30 segundos.
        currentTime += 10_000;

        const secondDecision =
          await runGuard();

        expectUnavailableRedirect(
          secondDecision
        );

        // No debe existir otra solicitud HTTP.
        httpTesting.expectNone(sessionUrl);

        // Simular que finalizaron los 30 segundos.
        currentTime += 21_000;

        const thirdDecisionPromise =
          runGuard();

        const thirdRequest =
          httpTesting.expectOne(sessionUrl);

        expect(
          thirdRequest.request.method
        ).toBe('GET');

        thirdRequest.flush({
          roles: ['Administrador']
        });

        const thirdDecision =
          await thirdDecisionPromise;

        expect(thirdDecision).toBe(true);

      } finally {
        clock.mockRestore();
      }
    }
  );

  function runGuard():
    Promise<boolean | UrlTree> {

    const route = {
      data: {
        roles: ['Administrador']
      }
    } as unknown as ActivatedRouteSnapshot;

    const state = {
      url: protectedUrl
    } as RouterStateSnapshot;

    const result =
      TestBed.runInInjectionContext(
        () => roleGuard(route, state)
      );

    return firstValueFrom(
      result as Observable<boolean | UrlTree>
    );
  }

  function authenticate(): void {

    session.setAuthentication(
      validTokenResponse()
    );
  }

  function validTokenResponse() {

    return {
      tokenType: 'Bearer',
      accessToken: 'role-guard-test-token',
      accessTokenExpiresAtUtc:
        new Date(
          Date.now() + 10 * 60_000
        ).toISOString()
    };
  }

  function expectRedirect(
    decision: boolean | UrlTree,
    expectedUrl: string
  ): void {

    expect(
      decision instanceof UrlTree
    ).toBe(true);

    expect(
      router.serializeUrl(
        decision as UrlTree
      )
    ).toBe(expectedUrl);
  }

  function expectUnavailableRedirect(
    decision: boolean | UrlTree
  ): void {

    expect(
      decision instanceof UrlTree
    ).toBe(true);

    const redirect =
      decision as UrlTree;

    expect(
      router.serializeUrl(
        redirect
      ).split('?')[0]
    ).toBe('/session-unavailable');

    expect(
      redirect.queryParams['returnUrl']
    ).toBe(protectedUrl);
  }
});
