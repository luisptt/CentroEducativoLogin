import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import {
  HttpTestingController,
  provideHttpClientTesting
} from '@angular/common/http/testing';
import { of } from 'rxjs';

import { SessionApiService } from '../../../core/session/session-api.service';
import { UserDirectoryPage } from './user-directory-page';
import { provideRouter } from '@angular/router';

describe('UserDirectoryPage', () => {
  let fixture: ComponentFixture<UserDirectoryPage>;
  let component: UserDirectoryPage;
  let http: HttpTestingController;

  const usuarioActivo = {
    id: 'b8ef902d-77b0-4eab-aa5a-596cbb52a3da',
    userName: 'maestro.prueba4',
    nombres: 'Maestro',
    apellidos: 'Prueba',
    email: null,
    emailConfirmed: false,
    activo: true,
    mfaConfigurado: false,
    roles: ['Maestro']
  };

  const usuarioInactivo = {
    ...usuarioActivo,
    id: 'b8ef902d-77b0-4eab-aa5a-596cbb52a3db',
    userName: 'maestro.baja.f3',
    activo: false
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [UserDirectoryPage],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        {
          provide: SessionApiService,
          useValue: {
            getCurrentSession: () => of({
              userName: 'administrador.inicial'
          })
          }
        }
      ]
    }).compileComponents();

    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(UserDirectoryPage);
    component = fixture.componentInstance;
    fixture.detectChanges();

    const listado = http.expectOne('/api/users');
    expect(listado.request.method).toBe('GET');
    listado.flush([usuarioActivo, usuarioInactivo]);
    fixture.detectChanges();
  });

  afterEach(() => {
    http.verify();
  });

  it('muestra las cuentas con sus estados', () => {
    expect(component.usuarios().length).toBe(2);
    expect(component.totalActivos()).toBe(1);
    expect(component.totalInactivos()).toBe(1);
    expect(fixture.nativeElement.textContent).toContain('maestro.prueba4');
  });

  it('no permite abrir la edición de un usuario inactivo', () => {
    component.abrirEdicionCorreo(usuarioInactivo);
    expect(component.usuarioEditando()).toBeNull();
  });

  it('rechaza un correo inválido sin llamar al servidor', () => {
    component.abrirEdicionCorreo(usuarioActivo);
    component.correoEditado.set('correo-invalido');

    component.guardarCorreo();

    expect(component.errorCorreo()).toContain('válido');
    http.expectNone(req => req.method === 'PUT');
  });

  it('envía el cambio de correo y actualiza el listado', () => {
    component.abrirEdicionCorreo(usuarioActivo);
    component.correoEditado.set('docente.ejemplo@gmail.com');

    component.guardarCorreo();

    const cambio = http.expectOne(
      `/api/users/${usuarioActivo.id}/email`
    );
    expect(cambio.request.method).toBe('PUT');
    expect(cambio.request.body).toEqual({
      email: 'docente.ejemplo@gmail.com'
    });

    cambio.flush({
      usuarioId: usuarioActivo.id,
      email: 'docente.ejemplo@gmail.com',
      emailConfirmed: false,
      actualizado: true
    });

    const recarga = http.expectOne('/api/users');
    recarga.flush([
      { ...usuarioActivo, email: 'docente.ejemplo@gmail.com' },
      usuarioInactivo
    ]);

    expect(component.usuarioEditando()).toBeNull();
    expect(component.usuarios()[0].email).toBe('docente.ejemplo@gmail.com');
    expect(component.exito()).toContain('actualizado');
  });
});
