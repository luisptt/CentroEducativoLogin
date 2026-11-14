import {
  ComponentFixture,
  TestBed
} from '@angular/core/testing';

import {
  AcademicDatePickerComponent
} from './academic-date-picker';

describe('AcademicDatePickerComponent', () => {
  let fixture:
    ComponentFixture<AcademicDatePickerComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [AcademicDatePickerComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(
      AcademicDatePickerComponent
    );
  });

  it('muestra fechas en DD/MM/AAAA', () => {
    fixture.componentInstance.value = '2026-01-07';
    fixture.detectChanges();

    expect(
      fixture.componentInstance.displayValue
    ).toBe('07/01/2026');
  });
});