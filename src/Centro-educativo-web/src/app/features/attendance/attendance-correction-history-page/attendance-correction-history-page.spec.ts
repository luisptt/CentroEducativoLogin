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
  AttendanceCorrectionHistoryPage
} from './attendance-correction-history-page';

describe('AttendanceCorrectionHistoryPage', () => {

  let httpMock: HttpTestingController;

  beforeEach(async () => {

    await TestBed.configureTestingModule({
      imports: [
        AttendanceCorrectionHistoryPage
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

  it('consulta el historial al iniciar', () => {

    const fixture =
      TestBed.createComponent(AttendanceCorrectionHistoryPage);

    fixture.detectChanges();

    const request = httpMock.expectOne(req =>
      req.method === 'GET' &&
      req.url === '/api/attendance/correction-requests/history' &&
      req.params.get('limite') === '100'
    );

    request.flush([]);

    fixture.detectChanges();

    expect(
      fixture.componentInstance.registros().length
    ).toBe(0);

    fixture.destroy();
  });
});
