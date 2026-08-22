import { HttpErrorResponse } from '@angular/common/http';

export interface ApiError {
  readonly status: number;
  readonly code: string | null;
  readonly message: string;
  readonly correlationId: string | null;
  readonly validationMessages: readonly string[];
}

export function mapApiError(
  error: unknown
): ApiError {
  if (!(error instanceof HttpErrorResponse)) {
    return {
      status: 0,
      code: null,
      message:
        'Ocurrió un error inesperado. Intenta nuevamente.',
      correlationId: null,
      validationMessages: []
    };
  }

  if (error.status === 0) {
    return {
      status: 0,
      code: null,
      message:
        'No fue posible conectar con el servidor.',
      correlationId: null,
      validationMessages: []
    };
  }

  const body = isRecord(error.error)
    ? error.error
    : null;

  const validationMessages =
    extractValidationMessages(
      body?.['errors']
    );

  const title = readString(
    body,
    'title'
  );

  return {
    status: error.status,
    code: readString(body, 'code'),
    message:
      title ??
      defaultMessageForStatus(error.status),
    correlationId: readString(
      body,
      'correlationId'
    ),
    validationMessages
  };
}

function defaultMessageForStatus(
  status: number
): string {
  switch (status) {
    case 400:
      return 'Revisa los datos enviados.';
    case 401:
      return 'No fue posible completar la autenticación.';
    case 403:
      return 'No tienes permisos para realizar esta acción.';
    case 404:
      return 'El recurso solicitado no existe.';
    case 409:
      return 'La operación entra en conflicto con el estado actual.';
    case 413:
      return 'El archivo supera el tamaño permitido.';
    case 415:
      return 'El tipo de archivo no está permitido.';
    case 429:
      return 'Se realizaron demasiados intentos. Espera antes de continuar.';
    default:
      return 'El servidor no pudo completar la solicitud.';
  }
}

function extractValidationMessages(
  value: unknown
): string[] {
  if (!isRecord(value)) {
    return [];
  }

  const messages: string[] = [];

  for (const propertyValue of Object.values(value)) {
    if (!Array.isArray(propertyValue)) {
      continue;
    }

    for (const message of propertyValue) {
      if (
        typeof message === 'string' &&
        message.trim().length > 0
      ) {
        messages.push(message.trim());
      }
    }
  }

  return messages;
}

function readString(
  value: Record<string, unknown> | null,
  propertyName: string
): string | null {
  const propertyValue =
    value?.[propertyName];

  if (
    typeof propertyValue !== 'string' ||
    propertyValue.trim().length === 0
  ) {
    return null;
  }

  return propertyValue.trim();
}

function isRecord(
  value: unknown
): value is Record<string, unknown> {
  return (
    typeof value === 'object' &&
    value !== null &&
    !Array.isArray(value)
  );
}