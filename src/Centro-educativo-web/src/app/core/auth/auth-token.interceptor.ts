import {
  HttpHandlerFn,
  HttpInterceptorFn,
  HttpRequest
} from '@angular/common/http';
import { inject } from '@angular/core';

import { AuthSessionService } from './auth-session.service';

export const authTokenInterceptor: HttpInterceptorFn = (
  request: HttpRequest<unknown>,
  next: HttpHandlerFn
) => {
  const isApiRequest =
    request.url.startsWith('/api/');

  const isAuthenticationRequest =
    request.url.startsWith(
      '/api/authentication/'
    );

  if (
    !isApiRequest ||
    isAuthenticationRequest ||
    request.headers.has('Authorization')
  ) {
    return next(request);
  }

  const accessToken =
    inject(AuthSessionService).getAccessToken();

  if (accessToken === null) {
    return next(request);
  }

  return next(
    request.clone({
      setHeaders: {
        Authorization: `Bearer ${accessToken}`
      }
    })
  );
};