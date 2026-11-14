
import {
  routes
} from './app.routes';

describe('Angular Route Security', () => {

  it(
    'should keep the wildcard route at the end',
    () => {

      const lastRoute =
        routes[routes.length - 1];

      expect(lastRoute.path).toBe('**');
    }
  );

  it(
    'should register session-unavailable before protected routes',
    () => {

      const unavailableIndex =
        routes.findIndex(
          route =>
            route.path === 'session-unavailable'
        );

      const protectedLayoutIndex =
        routes.findIndex(
          route =>
            route.path === '' &&
            route.children !== undefined
        );

      expect(unavailableIndex)
        .toBeGreaterThanOrEqual(0);

      expect(protectedLayoutIndex)
        .toBeGreaterThanOrEqual(0);

      expect(unavailableIndex)
        .toBeLessThan(protectedLayoutIndex);
    }
  );

  it(
    'should allow access to session-unavailable without authentication',
    () => {

      const unavailableRoute =
        routes.find(
          route =>
            route.path === 'session-unavailable'
        );

      expect(unavailableRoute)
        .toBeDefined();

      expect(unavailableRoute?.canActivate)
        .toBeUndefined();

      expect(unavailableRoute?.canMatch)
        .toBeUndefined();

      expect(unavailableRoute?.loadComponent)
        .toBeDefined();
    }
  );

});
