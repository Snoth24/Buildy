/**
 * Typed HTTP Client Base
 * Always routes requests through Angular HttpClient so auth, CSRF, error, loading,
 * and mock interceptors apply consistently in both simulated and real API modes.
 */

import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { PaginatedRequest, PaginatedResponse } from '../models';

@Injectable({ providedIn: 'root' })
export class ApiClient {
  protected readonly http = inject(HttpClient);
  protected readonly baseUrl = environment.apiBaseUrl;

  protected get<T>(endpoint: string, params?: HttpParams): Observable<T> {
    return this.request<T>('GET', endpoint, undefined, params);
  }

  protected post<T>(endpoint: string, body: unknown, params?: HttpParams): Observable<T> {
    return this.request<T>('POST', endpoint, body, params);
  }

  protected put<T>(endpoint: string, body: unknown, params?: HttpParams): Observable<T> {
    return this.request<T>('PUT', endpoint, body, params);
  }

  protected patch<T>(endpoint: string, body: unknown, params?: HttpParams): Observable<T> {
    return this.request<T>('PATCH', endpoint, body, params);
  }

  protected delete<T>(endpoint: string, params?: HttpParams): Observable<T> {
    return this.request<T>('DELETE', endpoint, undefined, params);
  }

  protected getList<T>(endpoint: string, request: PaginatedRequest): Observable<PaginatedResponse<T>> {
    let params = new HttpParams()
      .set('page', request.page.toString())
      .set('pageSize', request.pageSize.toString());

    if (request.sortBy) {
      params = params.set('sortBy', request.sortBy);
    }
    if (request.sortDirection) {
      params = params.set('sortDirection', request.sortDirection);
    }
    if (request.filters) {
      for (const [key, value] of Object.entries(request.filters)) {
        if (value !== undefined && value !== null && value !== '') {
          params = params.set(key, String(value));
        }
      }
    }

    return this.get<PaginatedResponse<T>>(endpoint, params);
  }

  protected request<T>(
    method: string,
    endpoint: string,
    body?: unknown,
    params?: HttpParams
  ): Observable<T> {
    const url = endpoint.startsWith('http') ? endpoint : `${this.baseUrl}${endpoint}`;
    const isFormData = typeof FormData !== 'undefined' && body instanceof FormData;
    const headers = isFormData
      ? undefined
      : new HttpHeaders({ 'Content-Type': 'application/json' });

    return this.http
      .request<T>(method, url, { body, params, headers })
      .pipe(catchError(err => throwError(() => err)));
  }
}
