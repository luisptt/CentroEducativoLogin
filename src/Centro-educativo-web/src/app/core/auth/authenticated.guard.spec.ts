import {
  TestBed
} from '@angular/core/testing';

import {
  ActivatedRouteSnapshot,
  provideRouter,
  Router,
  RouterStateSnapshot,
  UrlTree
} from '@angular/router';

import {
  AuthSessionService
} from './auth-session.service';

import {
  authenticatedGuard
} from './authenticated.guard';

describe('authenticatedGuard', () => {
  let authenticated: boolean;

  beforeEach(() => {
    authenticated = false;

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),

        {
          provide: AuthSessionService,
          useValue: {
            isAuthenticated:
              () => authenticated
          }
        }
      ]
    });
  });

  it(
    'should allow an authenticated user',
    () => {
      authenticated = true;

      const result =
        executeGuard();

      expect(result).toBe(true);
    }
  );

  it(
    'should redirect an unauthenticated user to login',
    () => {
      const router =
        TestBed.inject(Router);

      const result =
        executeGuard() as UrlTree;

      expect(
        router.serializeUrl(result)
      ).toBe('/login');
    }
  );

  function executeGuard(): unknown {
    return TestBed.runInInjectionContext(
      () =>
        authenticatedGuard(
          {} as ActivatedRouteSnapshot,
          {} as RouterStateSnapshot
        )
    );
  }
});