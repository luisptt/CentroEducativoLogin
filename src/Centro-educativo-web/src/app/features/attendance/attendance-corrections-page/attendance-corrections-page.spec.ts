import {
  TestBed
} from '@angular/core/testing';

import {
  provideHttpClient
} from '@angular/common/http';

import {
  HttpTestingController,
  provideHttpClientTesting
} from '@angular/common/http/testing';

import {
  AttendanceCorrectionsPage
} from './attendance-corrections-page';

describe('AttendanceCorrectionsPage', () => {

  let httpMock: HttpTestingController;

  beforeEach(async () => {

    await TestBed.configureTestingModule({
      imports: [
        AttendanceCorrectionsPage
      ],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting()
      ]
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('consulta las solicitudes pendientes', () => {

    const fixture =
      TestBed.createComponent(AttendanceCorrectionsPage);

    fixture.detectChanges();

    const request = httpMock.expectOne(req =>
      req.method === 'GET' &&
      req.url === '/api/attendance/correction-requests/pending'
    );

    request.flush([]);

    expect(
      fixture.componentInstance.solicitudes().length
    ).toBe(0);

    fixture.destroy();
  });

  it('no permite resolver sin una solicitud seleccionada', () => {

    const fixture =
      TestBed.createComponent(AttendanceCorrectionsPage);

    fixture.detectChanges();

    httpMock.expectOne(
      '/api/attendance/correction-requests/pending'
    ).flush([]);

    fixture.componentInstance.resolver('APROBAR');

    httpMock.expectNone(req =>
      req.method === 'PUT' &&
      req.url.includes('/correction-requests/')
    );

    expect(
      fixture.componentInstance.errorAccion()
    ).not.toBeNull();

    fixture.destroy();
  });

});