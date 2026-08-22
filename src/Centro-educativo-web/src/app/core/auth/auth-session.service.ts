import { Injectable, signal } from '@angular/core';

import { AuthenticationTokenResponse } from './auth.models';

interface AccessTokenState {
  readonly accessToken: string;
  readonly expiresAtEpochMilliseconds: number;
}

@Injectable({
  providedIn: 'root'
})
export class AuthSessionService {
  private static readonly expirationSkewMilliseconds =
    30_000;

  private readonly tokenState =
    signal<AccessTokenState | null>(null);

  setAuthentication(
    response: AuthenticationTokenResponse
  ): void {
    if (
      response.tokenType.toLowerCase() !== 'bearer' ||
      response.accessToken.trim().length === 0
    ) {
      throw new Error(
        'La respuesta de autenticación no contiene un token válido.'
      );
    }

    const expiresAtEpochMilliseconds = Date.parse(
      response.accessTokenExpiresAtUtc
    );

    if (
      Number.isNaN(expiresAtEpochMilliseconds) ||
      expiresAtEpochMilliseconds <= Date.now()
    ) {
      throw new Error(
        'La respuesta de autenticación contiene una expiración inválida.'
      );
    }

    this.tokenState.set({
      accessToken: response.accessToken,
      expiresAtEpochMilliseconds
    });
  }

  getAccessToken(): string | null {
    const state = this.tokenState();

    if (state === null) {
      return null;
    }

    const expirationThreshold =
      Date.now() +
      AuthSessionService.expirationSkewMilliseconds;

    if (
      state.expiresAtEpochMilliseconds <=
      expirationThreshold
    ) {
      this.clear();
      return null;
    }

    return state.accessToken;
  }

  isAuthenticated(): boolean {
    return this.getAccessToken() !== null;
  }

  clear(): void {
    this.tokenState.set(null);
  }
}