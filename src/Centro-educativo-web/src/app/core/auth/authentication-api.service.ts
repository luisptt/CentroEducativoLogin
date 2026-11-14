import {
  HttpClient,
  HttpHeaders
} from '@angular/common/http';

import {
  inject,
  Injectable
} from '@angular/core';

import { Observable } from 'rxjs';

import {
  AuthenticationTokenResponse,
  AuthenticatorSetupRequest,
  AuthenticatorSetupResponse,
  MfaVerificationRequest,
  PasswordLoginRequest,
  PasswordLoginResponse
} from './auth.models';

/**
 * Respuesta al renovar una sesión.
 *
 * El Refresh Token no se entrega en JSON:
 * permanece en una cookie HttpOnly.
 */
export interface RestoredSessionResponse {
  tokenType: string;
  accessToken: string;
  accessTokenExpiresAtUtc: string;
}

@Injectable({
  providedIn: 'root'
})
export class AuthenticationApiService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl =
    '/api/authentication';

  /**
   * Opciones para solicitudes relacionadas
   * con la cookie de sesión.
   *
   * El backend valida el encabezado,
   * el origen y las condiciones de HTTPS.
   */
  private readonly sessionOptions = {
    headers: new HttpHeaders({
      'X-Centro-Session-Request': '1'
    }),
    withCredentials: true
  };

  /**
   * Paso 1: Validar usuario y contraseña.
   *
   * No entrega un JWT.
   * Genera el desafío de autenticación MFA.
   */
  passwordLogin(
    request: PasswordLoginRequest
  ): Observable<PasswordLoginResponse> {

    return this.http.post<PasswordLoginResponse>(
      `${this.baseUrl}/password`,
      request
    );
  }

  /**
   * Paso 2: Preparar el autenticador.
   *
   * Se utiliza cuando el usuario necesita
   * configurar su aplicación MFA.
   */
  setupAuthenticator(
    request: AuthenticatorSetupRequest
  ): Observable<AuthenticatorSetupResponse> {

    return this.http.post<AuthenticatorSetupResponse>(
      `${this.baseUrl}/authenticator/setup`,
      request
    );
  }

  /**
   * Paso 3: Verificar MFA.
   *
   * El backend devuelve el JWT de acceso
   * y establece el Refresh Token mediante
   * una cookie HttpOnly.
   */
  verifyMfa(
    request: MfaVerificationRequest
  ): Observable<AuthenticationTokenResponse> {

    return this.http.post<AuthenticationTokenResponse>(
      `${this.baseUrl}/mfa/verify`,
      request,
      this.sessionOptions
    );
  }

  /**
   * Recuperar una sesión existente.
   *
   * El navegador envía la cookie HttpOnly.
   * El backend rota el Refresh Token y
   * devuelve un nuevo JWT de acceso.
   */
  refreshSession(): Observable<RestoredSessionResponse> {

    return this.http.post<RestoredSessionResponse>(
      `${this.baseUrl}/session/refresh`,
      {},
      this.sessionOptions
    );
  }

  /**
   * Cerrar la sesión.
   *
   * El backend revoca el Refresh Token
   * y solicita eliminar la cookie.
   */
  logout(): Observable<void> {

    return this.http.post<void>(
      `${this.baseUrl}/session/logout`,
      {},
      this.sessionOptions
    );
  }
}
