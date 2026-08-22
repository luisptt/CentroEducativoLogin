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
  CurrentSessionResponse
} from './session.models';

@Injectable({
  providedIn: 'root'
})
export class SessionApiService {
  private readonly http =
    inject(HttpClient);

  getCurrentSession():
    Observable<CurrentSessionResponse> {
    return this.http.get<CurrentSessionResponse>(
      '/api/session'
    );
  }
}