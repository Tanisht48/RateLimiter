import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { catchError, map, Observable, of } from 'rxjs';
import { environment } from '../../environments/environment';
import { RateLimitResponse, RateLimitStats } from '../models/rate-limit.models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private http = inject(HttpClient);
  private base = environment.apiUrl;

  fireRequest(path: string, method: string, userId: string): Observable<RateLimitResponse> {
    const t0      = Date.now();
    const headers = new HttpHeaders({ 'X-User-Id': userId, 'Content-Type': 'application/json' });

    return this.http.request(method, `${this.base}${path}`, {
      headers,
      body:    method === 'POST' ? {} : undefined,
      observe: 'response',
    }).pipe(
      map(res => ({
        status:     res.status,
        ok:         true,
        limit:      this.header(res.headers.get('X-RateLimit-Limit')),
        remaining:  this.header(res.headers.get('X-RateLimit-Remaining')),
        retryAfter: res.headers.get('Retry-After'),
        ms:         Date.now() - t0,
      })),
      catchError((err: HttpErrorResponse) => of({
        status:     err.status,
        ok:         false,
        limit:      this.header(err.headers?.get('X-RateLimit-Limit')),
        remaining:  this.header(err.headers?.get('X-RateLimit-Remaining')),
        retryAfter: err.headers?.get('Retry-After') ?? null,
        ms:         Date.now() - t0,
      })),
    );
  }

  getStats(): Observable<RateLimitStats> {
    return this.http.get<RateLimitStats>(`${this.base}/stats`);
  }

  private header(value: string | null | undefined): number | null {
    return value != null ? +value : null;
  }
}
