
export type AuthenticationChallengePurpose =
  | 'setupAuthenticator'
  | 'verifyAuthenticator';

export interface PasswordLoginRequest {
  readonly userName: string;
  readonly password: string;
}

export interface PasswordLoginResponse {
  readonly challengePurpose: AuthenticationChallengePurpose;
  readonly challengeToken: string;
  readonly challengeExpiresAtUtc: string;
}

export interface AuthenticatorSetupRequest {
  readonly challengeToken: string;
}

export interface AuthenticatorSetupResponse {
  readonly sharedKey: string;
  readonly authenticatorUri: string;
  readonly challengeExpiresAtUtc: string;
}

export interface MfaVerificationRequest {
  readonly challengeToken: string;
  readonly code: string;
}

/**
 * JWT entregado después de verificar MFA.
 *
 * El Refresh Token no forma parte de
 * esta respuesta. El backend lo establece
 * mediante una cookie HttpOnly.
 */
export interface AuthenticationTokenResponse {
  readonly tokenType: string;
  readonly accessToken: string;
  readonly accessTokenExpiresAtUtc: string;
}
