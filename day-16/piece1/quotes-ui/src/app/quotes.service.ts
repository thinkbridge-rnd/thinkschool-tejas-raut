import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { CreateQuoteRequest, Quote } from './quote';

@Injectable({ providedIn: 'root' })
export class QuotesService {
  private readonly http = inject(HttpClient);

  // The API requires both page and size and returns a plain array (no wrapper).
  getQuotes(page: number, size: number): Observable<Quote[]> {
    const params = new HttpParams().set('page', page).set('size', size);
    return this.http.get<Quote[]>('/api/quotes', { params });
  }

  // Returns a single quote object (same fields as a list item); 404 if it does not exist.
  getQuoteById(id: number): Observable<Quote> {
    return this.http.get<Quote>(`/api/quotes/${id}`);
  }

  // Returns the created quote; 400 carries per-field messages in `errors`.
  createQuote(request: CreateQuoteRequest): Observable<Quote> {
    return this.http.post<Quote>('/api/quotes', request);
  }
}
