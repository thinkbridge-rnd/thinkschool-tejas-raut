import { describe, it, expect, afterEach } from 'vitest';
import { HttpRequest, HttpResponse } from '@angular/common/http';
import { of } from 'rxjs';
import { authInterceptor } from './auth.interceptor';

describe('Auth Interceptor', () => {

  afterEach(() => {
    sessionStorage.removeItem('access_token');
  });

  it('should preserve an existing Authorization header', () => {

    // Arrange
    sessionStorage.setItem('access_token', 'token-A');

    const request = new HttpRequest('GET', '/api/quotes', {
      headers: undefined
    }).clone({
      setHeaders: {
        Authorization: 'Bearer token-B'
      }
    });

    // Act and Assert
    authInterceptor(request, (req) => {
      expect(req.headers.get('Authorization'))
        .toBe('Bearer token-B');

      return of(new HttpResponse());
    });
  });
});