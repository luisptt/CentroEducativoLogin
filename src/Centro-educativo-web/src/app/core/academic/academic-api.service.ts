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
  AcademicCourse,
  AcademicCycle,
  AcademicCapabilities,
  CreateAcademicCycleRequest,
  AcademicGroup,
  AcademicGroupCatalogs,
  CreateAcademicGroupRequest,
  AcademicSchedule,
  AcademicTeacher,
  AssignTeacherRequest,
  AssignTeacherResponse,
  PublishScheduleRequest,
  PublishScheduleResponse
} from './academic.models';

@Injectable({
  providedIn: 'root'
})
export class AcademicApiService {
  private readonly http =
    inject(HttpClient);

  getCycles():
    Observable<readonly AcademicCycle[]> {
    return this.http.get<
      readonly AcademicCycle[]
    >(
      '/api/academic/cycles'
    );
  }

  getGroups(
    cicloEscolarId: number
  ): Observable<readonly AcademicGroup[]> {
    return this.http.get<
      readonly AcademicGroup[]
    >(
      `/api/academic/cycles/` +
      `${cicloEscolarId}/groups`
    );
  }

  getCourses(
    gradoSeccionCicloId: number
  ): Observable<readonly AcademicCourse[]> {
    return this.http.get<
      readonly AcademicCourse[]
    >(
      `/api/academic/groups/` +
      `${gradoSeccionCicloId}/courses`
    );
  }

  getTeachers():
    Observable<readonly AcademicTeacher[]> {
    return this.http.get<
      readonly AcademicTeacher[]
    >(
      '/api/academic/teachers'
    );
  }

  assignTeacher(
    ofertaCursoId: number,
    request: AssignTeacherRequest
  ): Observable<AssignTeacherResponse> {
    return this.http.put<
      AssignTeacherResponse
    >(
      `/api/academic/course-offers/` +
      `${ofertaCursoId}/teacher-assignment`,
      request
    );
  }

    publishSchedule(
    horarioAcademicoId: number,
    request: PublishScheduleRequest
  ): Observable<PublishScheduleResponse> {
    return this.http.put<
      PublishScheduleResponse
    >(
      `/api/academic/schedules/` +
      `${horarioAcademicoId}/publish`,
      request
    );
  }

  getSchedule(
    gradoSeccionCicloId: number
  ): Observable<AcademicSchedule> {
    return this.http.get<AcademicSchedule>(
      `/api/academic/groups/` +
      `${gradoSeccionCicloId}/schedule`
    );
  }  

  getCapabilities(): Observable<AcademicCapabilities> {
    return this.http.get<AcademicCapabilities>(
      '/api/academic/capabilities'
    );
  }

  createCycle(
    request: CreateAcademicCycleRequest
  ): Observable<AcademicCycle> {
    return this.http.post<AcademicCycle>(
      '/api/academic/cycle-management',
      request
    );
  }

  getGroupCatalogs(): Observable<AcademicGroupCatalogs> {
    return this.http.get<AcademicGroupCatalogs>(
      '/api/academic/group-management/catalogs'
    );
  }

  createGroup(
    request: CreateAcademicGroupRequest
  ): Observable<AcademicGroup> {
    return this.http.post<AcademicGroup>(
      '/api/academic/group-management',
      request
    );
  }
}