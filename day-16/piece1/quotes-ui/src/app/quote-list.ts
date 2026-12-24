import { Component, DestroyRef, OnInit, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { AppError } from './app-error';
import { CreateQuoteForm } from './create-quote-form';
import { Quote } from './quote';
import { QuotesService } from './quotes.service';

type LoadStatus = 'loading' | 'success' | 'error';

@Component({
  selector: 'app-quote-list',
  imports: [CreateQuoteForm, RouterLink],
  templateUrl: './quote-list.html',
  styleUrl: './quote-list.css',
})
export class QuoteList implements OnInit {
  private readonly quotesService = inject(QuotesService);
  private readonly destroyRef = inject(DestroyRef);

  // Primary signals
  protected readonly quotes = signal<Quote[]>([]);  // all quotes fetched from the service
  protected readonly searchTerm = signal('');       // current search term input by the user

  protected readonly status = signal<LoadStatus>('loading');
  protected readonly loadError = signal('');

  // Derived from both quotes and searchTerm: case-insensitive match on text only.
  protected readonly filteredQuotes = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();  // input search term
    const all = this.quotes();                            // all available quotes

    if (term === '') {
      return all;
    }

    return all.filter((quote) => quote.text.toLowerCase().includes(term));
  });

  // Side effect only: logs the matching count whenever the filtered result changes.
  private readonly logMatchCount = effect(() => {
    console.log(`Matching quotes: ${this.filteredQuotes().length}`);
  });

  ngOnInit(): void {
    this.quotesService
      .getQuotes(1, 10)
      .pipe(takeUntilDestroyed(this.destroyRef)) // cancels the request when leaving the page
      .subscribe({
        next: (quotes) => {
          this.quotes.set(quotes);
          this.status.set('success');
        },
        error: (err: AppError) => {
          // userMessage explains a 4xx; anything else is a general failure.
          this.loadError.set(err.userMessage ?? 'Could not load quotes. Please try again.');
          this.status.set('error');
        },
      });
  }

  protected onSearch(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
  }
}
