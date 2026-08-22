import {
  HttpErrorResponse
} from '@angular/common/http';

import {
  mapApiError
} from './api-error';

describe('mapApiError', () => {
  it(
    'should map an authentication problem response',
    () => {
      const result = mapApiError(
        new HttpErrorResponse({
          status: 401,
          error: {
            title:
              'No fue posible completar la autenticación.',
            code: 'Authentication.Failed',
            correlationId:
              'correlation-id-for-test'
          }
        })
      );

      expect(result.status).toBe(401);

      expect(result.code)
        .toBe('Authentication.Failed');

      expect(result.message)
        .toBe(
          'No fue posible completar la autenticación.'
        );

      expect(result.correlationId)
        .toBe('correlation-id-for-test');
    }
  );

  it(
    'should extract validation messages',
    () => {
      const result = mapApiError(
        new HttpErrorResponse({
          status: 400,
          error: {
            errors: {
              UserName: [
                'El usuario es obligatorio.'
              ],
              Password: [
                'La contraseña no es válida.'
              ]
            }
          }
        })
      );

      expect(result.validationMessages)
        .toContain(
          'El usuario es obligatorio.'
        );

      expect(result.validationMessages)
        .toContain(
          'La contraseña no es válida.'
        );
    }
  );

  it(
    'should map a connection failure',
    () => {
      const result = mapApiError(
        new HttpErrorResponse({
          status: 0
        })
      );

      expect(result.status).toBe(0);

      expect(result.message)
        .toBe(
          'No fue posible conectar con el servidor.'
        );
    }
  );

  it(
    'should use the default forbidden message',
    () => {
      const result = mapApiError(
        new HttpErrorResponse({
          status: 403
        })
      );

      expect(result.message)
        .toBe(
          'No tienes permisos para realizar esta acción.'
        );
    }
  );

  it(
    'should map an unexpected exception',
    () => {
      const result = mapApiError(
        new Error('Unexpected error')
      );

      expect(result.status).toBe(0);

      expect(result.message)
        .toBe(
          'Ocurrió un error inesperado. Intenta nuevamente.'
        );
    }
  );
});