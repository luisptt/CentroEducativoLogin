import { provideRouter } from '@angular/router';
import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';

import { AttendanceRequestsPage } from './attendance-requests-page';
import { AttendanceRequestsApiService } from './attendance-requests-api.service';

describe('AttendanceRequestsPage', () => {

  it('muestra mensaje cuando no existen pendientes', async () => {

    await TestBed.configureTestingModule({
      imports: [AttendanceRequestsPage],
      providers: [provideRouter([]),
        {
          provide: AttendanceRequestsApiService,
          useValue: {
            obtenerPendientes: () => of([])
          }
        }
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(
      AttendanceRequestsPage
    );

    fixture.detectChanges();

    expect(
      fixture.nativeElement.textContent
    ).toContain('No hay solicitudes pendientes');

  });

});