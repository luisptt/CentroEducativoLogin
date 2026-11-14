import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

import {
  AcademicCourseManagementCatalog,
  AcademicCourseOfferCreated,
  AssignExistingAcademicCourseRequest,
  CreateAndAssignAcademicCourseRequest
} from './academic-course-management.models';

@Injectable({ providedIn: 'root' })
export class AcademicCourseManagementApiService {
  private readonly http = inject(HttpClient);

  getCatalog(
    groupId: number
  ): Observable<AcademicCourseManagementCatalog> {
    return this.http.get<AcademicCourseManagementCatalog>(
      `/api/academic/course-management/groups/${groupId}/catalog`
    );
  }

  assignExisting(
    groupId: number,
    request: AssignExistingAcademicCourseRequest
  ): Observable<AcademicCourseOfferCreated> {
    return this.http.post<AcademicCourseOfferCreated>(
      `/api/academic/course-management/groups/${groupId}/offers`,
      request
    );
  }

  createAndAssign(
    groupId: number,
    request: CreateAndAssignAcademicCourseRequest
  ): Observable<AcademicCourseOfferCreated> {
    return this.http.post<AcademicCourseOfferCreated>(
      `/api/academic/course-management/groups/${groupId}/courses`,
      request
    );
  }
}