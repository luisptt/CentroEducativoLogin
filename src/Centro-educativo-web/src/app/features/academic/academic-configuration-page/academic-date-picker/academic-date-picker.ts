import {
  Component,
  ElementRef,
  EventEmitter,
  Input,
  Output,
  ViewChild
} from '@angular/core';

@Component({
  selector: 'app-academic-date-picker',
  standalone: true,
  imports: [],
  templateUrl: './academic-date-picker.html',
  styleUrl: './academic-date-picker.scss'
})
export class AcademicDatePickerComponent {

  @Input() value = '';
  @Input() min = '';
  @Input() max = '';
  @Input() disabled = false;
  @Input() required = false;
  @Input() inputId = '';

  @Output() readonly valueChange =
    new EventEmitter<string>();

  @ViewChild('nativePicker', { static: true })
  private nativePicker!: ElementRef<HTMLInputElement>;

  get displayValue(): string {
    const match =
      /^(\d{4})-(\d{2})-(\d{2})$/.exec(
        this.value ?? ''
      );

    if (!match) {
      return '';
    }

    return `${match[3]}/${match[2]}/${match[1]}`;
  }

  openCalendar(): void {
    if (this.disabled) {
      return;
    }

    const picker = this.nativePicker.nativeElement;

    try {
      // Se ejecuta directamente desde un clic.
      // Mantiene el calendario nativo.
      picker.showPicker();
    } catch {
      // Alternativa para navegadores sin soporte.
      picker.focus();
      picker.click();
    }
  }

  onNativeChange(event: Event): void {
    const input = event.target as HTMLInputElement;

    // Mantener ISO para el backend.
    this.valueChange.emit(input.value);
  }
}