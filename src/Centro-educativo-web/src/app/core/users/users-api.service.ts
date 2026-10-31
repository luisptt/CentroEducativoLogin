import {
  HttpClient
} from '@angular/common/http';

import {
  inject,
  Injectable
} from '@angular/core';

import {
  Observable
} from 'rxjs';

import {
  RegisterUserRequest,
  RegisterUserResponse
} from './user-registration.models';

@Injectable({
  providedIn: 'root'
})
export class UsersApiService {
  private readonly http =
    inject(HttpClient);

  register(
    request: RegisterUserRequest
  ): Observable<RegisterUserResponse> {
    const body = new FormData();

    body.append(
      'Nombres',
      request.nombres
    );

    body.append(
      'Apellidos',
      request.apellidos
    );

    body.append(
      'UserName',
      request.userName
    );

    body.append(
      'PhoneNumber',
      request.phoneNumber
    );

    body.append(
      'Email',
      request.email
    );

    body.append(
      'Password',
      request.password
    );

    body.append(
      'PasswordConfirmation',
      request.passwordConfirmation
    );

    body.append(
      'Role',
      request.role
    );

    body.append(
      'Document',
      request.document,
      request.document.name
    );

    return this.http.post<RegisterUserResponse>(
      '/api/users',
      body
    );
  }
}