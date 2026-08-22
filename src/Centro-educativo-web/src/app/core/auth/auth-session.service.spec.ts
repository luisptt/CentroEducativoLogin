import { TestBed } from '@angular/core/testing';

import {
  AuthenticationTokenResponse
} from './auth.models';

import {
  AuthSessionService
} from './auth-session.service';

describe('AuthSessionService', () => {
  let service: AuthSessionService;

  beforeEach(() => {
    TestBed.configureTestingModule({});

    service = TestBed.inject(
      AuthSessionService
    );

    localStorage.clear();
    sessionStorage.clear();
  });

  afterEach(() => {
    service.clear();

    localStorage.clear();
    sessionStorage.clear();
  });

  it(
    'should keep a valid access token in memory',
    () => {
      const response = createTokenResponse();

      service.setAuthentication(response);

      expect(service.getAccessToken())
        .toBe(response.accessToken);

      expect(service.isAuthenticated())
        .toBe(true);
    }
  );

  it(
    'should reject a token type other than Bearer',
    () => {
      const response = createTokenResponse({
        tokenType: 'Basic'
      });

      expect(() =>
        service.setAuthentication(response)
      ).toThrowError(/token válido/i);
    }
  );

  it(
    'should reject an empty access token',
    () => {
      const response = createTokenResponse({
        accessToken: '   '
      });

      expect(() =>
        service.setAuthentication(response)
      ).toThrowError(/token válido/i);
    }
  );

  it(
    'should reject an expired access token',
    () => {
      const response = createTokenResponse({
        accessTokenExpiresAtUtc:
          new Date(
            Date.now() - 60_000
          ).toISOString()
      });

      expect(() =>
        service.setAuthentication(response)
      ).toThrowError(/expiración inválida/i);
    }
  );

  it(
    'should remove the access token when cleared',
    () => {
      service.setAuthentication(
        createTokenResponse()
      );

      service.clear();

      expect(service.getAccessToken())
        .toBeNull();

      expect(service.isAuthenticated())
        .toBe(false);
    }
  );

  it(
    'should not persist tokens in browser storage',
    () => {
      service.setAuthentication(
        createTokenResponse()
      );

      expect(localStorage.length).toBe(0);
      expect(sessionStorage.length).toBe(0);
    }
  );
});

function createTokenResponse(
  overrides:
    Partial<AuthenticationTokenResponse> = {}
): AuthenticationTokenResponse {
  return {
    tokenType: 'Bearer',
    accessToken: 'access-token-for-unit-test',

    accessTokenExpiresAtUtc:
      new Date(
        Date.now() + 10 * 60_000
      ).toISOString(),

    refreshToken: 'refresh-token-for-unit-test',

    refreshTokenExpiresAtUtc:
      new Date(
        Date.now() + 7 * 24 * 60 * 60_000
      ).toISOString(),

    ...overrides
  };
}