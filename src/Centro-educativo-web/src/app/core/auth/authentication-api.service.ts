import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import {
  AuthenticationTokenResponse,
  AuthenticatorSetupRequest,
  AuthenticatorSetupResponse,
  MfaVerificationRequest,
  PasswordLoginRequest,
  PasswordLoginResponse
} from './auth.models';

@Injectable({
  providedIn: 'root'
})
export class AuthenticationApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/authentication';

  passwordLogin(
    request: PasswordLoginRequest
  ): Observable<PasswordLoginResponse> {
    return this.http.post<PasswordLoginResponse>(
      `${this.baseUrl}/password`,
      request
    );
  }

  setupAuthenticator(
    request: AuthenticatorSetupRequest
  ): Observable<AuthenticatorSetupResponse> {
    return this.http.post<AuthenticatorSetupResponse>(
      `${this.baseUrl}/authenticator/setup`,
      request
    );
  }

  verifyMfa(
    request: MfaVerificationRequest
  ): Observable<AuthenticationTokenResponse> {
    return this.http.post<AuthenticationTokenResponse>(
      `${this.baseUrl}/mfa/verify`,
      request
    );
  }
}