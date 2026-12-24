import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, map, tap } from 'rxjs';
import { ACCESS_TOKEN_KEY } from './auth.interceptor';

// Body of POST /api/auth/login
export interface LoginRequest {
  email: string;
  password: string;
}

// 200 response of POST /api/auth/login
interface LoginResponse {
  access_token: string;
  refresh_token: string; // not stored: the app does not refresh tokens
  expires_in: number; // seconds
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  // True while a token is stored. It does not check whether the token has expired.
  private readonly loggedIn = signal(!!sessionStorage.getItem(ACCESS_TOKEN_KEY)?.trim());
  readonly isLoggedIn = this.loggedIn.asReadonly();

  // Stores the access token on success; the API answers 401 for any rejected login.
  login(request: LoginRequest): Observable<void> {
    return this.http.post<LoginResponse>('/api/auth/login', request).pipe(
      tap((response) => {
        sessionStorage.setItem(ACCESS_TOKEN_KEY, response.access_token);
        this.loggedIn.set(true);
      }),
      map(() => undefined),
    );
  }

  logout(): void {
    sessionStorage.removeItem(ACCESS_TOKEN_KEY);
    this.loggedIn.set(false);
  }
}
