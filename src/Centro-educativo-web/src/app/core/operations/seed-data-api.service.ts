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
  SeedDataResponse
} from './seed-data.models';

@Injectable({
  providedIn: 'root'
})
export class SeedDataApiService {
  private readonly http = inject(HttpClient);

  executeCommit(): Observable<SeedDataResponse> {
    return this.http.post<SeedDataResponse>(
      '/api/seed-data',
      null,
      {
        params: {
          mode: 'commit'
        }
      }
    );
  }
}
