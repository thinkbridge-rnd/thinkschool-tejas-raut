import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, catchError, map, switchMap, tap } from 'rxjs';
import { AppError } from './app-error';
import { Quote } from './quote';
import { QuotesService } from './quotes.service';

type DetailStatus = 'loading' | 'success' | 'invalidId' | 'notFound' | 'error';

@Component({
  selector: 'app-quote-detail',
  imports: [RouterLink],
  templateUrl: './quote-detail.html',
  styleUrl: './quote-detail.css',
})
export class QuoteDetail {
  private readonly quotesService = inject(QuotesService);

  protected readonly quoteId = signal<number | null>(null);
  protected readonly quote = signal<Quote | null>(null);
  protected readonly status = signal<DetailStatus>('loading');
  protected readonly loadError = signal('');

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(
        map((params) => parseQuoteId(params.get('id'))),
        tap((id) => {
          this.quoteId.set(id);
          this.quote.set(null);
          this.status.set(id === null ? 'invalidId' : 'loading');
        }),
        // switchMap cancels the previous request if the id changes.
        switchMap((id) => (id === null ? EMPTY : this.loadQuote(id))),
        takeUntilDestroyed(),
      )
      .subscribe((quote) => {
        this.quote.set(quote);
        this.status.set('success');
      });
  }

  // Errors are handled here, so a failed request does not stop later id changes from loading.
  private loadQuote(id: number) {
    return this.quotesService.getQuoteById(id).pipe(
      catchError((err: AppError) => {
        this.loadError.set(err.userMessage ?? 'Could not load quote details. Please try again.');
        this.status.set(err.status === 404 ? 'notFound' : 'error');
        return EMPTY;
      }),
    );
  }
}

// Largest id the API accepts: its route is /api/quotes/{id:int}, a 32-bit C# int.
const MAX_QUOTE_ID = 2147483647;

// Route parameters are strings. Only whole numbers from 1 to MAX_QUOTE_ID are valid ids; anything
// else, such as "abc" or "slow" (a different API endpoint), returns null and is never sent to the API.
function parseQuoteId(value: string | null): number | null {
  if (value === null || !/^[1-9]\d*$/.test(value)) {
    return null;
  }

  const id = Number(value);

  return id <= MAX_QUOTE_ID ? id : null;
}
