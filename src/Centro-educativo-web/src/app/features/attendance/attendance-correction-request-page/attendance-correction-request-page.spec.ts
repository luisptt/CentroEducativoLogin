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
  AttendanceCorrectionRequestPage
} from './attendance-correction-request-page';

describe('AttendanceCorrectionRequestPage', () => {

  let httpMock: HttpTestingController;

  beforeEach(async () => {

    await TestBed.configureTestingModule({
      imports: [
        AttendanceCorrectionRequestPage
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

  it('no envia solicitudes sin una asistencia seleccionada', () => {

    const fixture =
      TestBed.createComponent(AttendanceCorrectionRequestPage);

    fixture.componentInstance.enviarSolicitud();

    httpMock.expectNone(request =>
      request.method === 'POST' &&
      request.url === '/api/attendance/correction-requests'
    );

    expect(fixture.componentInstance.resultado).toBeNull();

    fixture.destroy();
  });

  it('consulta grupos asignados por fecha', () => {

    const fixture =
      TestBed.createComponent(AttendanceCorrectionRequestPage);

    fixture.componentInstance.fecha = '2026-09-22';

    fixture.componentInstance.cargarGrupos();

    const request = httpMock.expectOne(req =>
      req.method === 'GET' &&
      req.url === '/api/attendance/my-groups' &&
      req.params.get('fecha') === '2026-09-22'
    );

    request.flush([
      {
        gradoSeccionCicloId: 3,
        cicloEscolarId: 1,
        grado: 'Tercero Básico',
        seccion: 'A'
      }
    ]);

    expect(fixture.componentInstance.grupos.length).toBe(1);

    fixture.destroy();
  });

});
