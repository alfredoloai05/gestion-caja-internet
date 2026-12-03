import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Profile } from './auth';

@Injectable({ providedIn: 'root' })
export class AuthApi {
  private readonly http = inject(HttpClient);

  login(username: string, password: string) {
    return this.http.post<Profile & { token: string }>('/api/auth/login', { username, password });
  }

  profile() { return this.http.get<Profile>('/api/auth/me'); }
  logout() { return this.http.post<void>('/api/auth/logout', {}); }

  recover(username: string) {
    return this.http.post<{ message: string }>('/api/auth/forgot-password', { username });
  }

  reset(token: string, password: string) {
    return this.http.post<void>('/api/auth/reset-password', { token, password });
  }
}
