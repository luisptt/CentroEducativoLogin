import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';

import { AttendanceRegisterPage } from './attendance-register-page';

describe('AttendanceRegisterPage', () => {
  it('should create', async () => {
    await TestBed.configureTestingModule({
      imports: [AttendanceRegisterPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([])
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(
      AttendanceRegisterPage
    );

    expect(fixture.componentInstance).toBeTruthy();
  });
});