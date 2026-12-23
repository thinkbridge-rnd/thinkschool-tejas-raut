import { Component, DestroyRef, OnInit, computed, effect, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AppError } from './app-error';
import { CreateQuoteForm } from './create-quote-form';
import { Quote } from './quote';
import { QuotesService } from './quotes.service';

type LoadStatus = 'loading' | 'success' | 'error';
type DetailStatus = 'idle' | 'loading' | 'success' | 'notFound' | 'error';

@Component({
  selector: 'app-root',
  imports: [CreateQuoteForm],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App implements OnInit {
  private readonly quotesService = inject(QuotesService);

  // Primary signals
  protected readonly quotes = signal<Quote[]>([]);  // all quotes fetched from the service
  protected readonly searchTerm = signal('');       // current search term input by the user

  protected readonly status = signal<LoadStatus>('loading');
  protected readonly loadError = signal('');

  // Detail state: kept separate from the list state so a detail failure never hides the list.
  protected readonly selectedId = signal<number | null>(null);
  protected readonly selectedQuote = signal<Quote | null>(null);
  protected readonly detailStatus = signal<DetailStatus>('idle');
  protected readonly detailError = signal('');

  // The in-flight detail request. Unsubscribing cancels it, so its response can never arrive.
  private detailSubscription: Subscription | null = null;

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

  constructor() {
    inject(DestroyRef).onDestroy(() => this.detailSubscription?.unsubscribe());
  }

  ngOnInit(): void {
    this.quotesService.getQuotes(1, 10).subscribe({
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

  protected selectQuote(id: number): void {
    // Cancel the previous request first: an older response cannot overwrite this selection.
    this.detailSubscription?.unsubscribe();

    this.selectedId.set(id);
    this.selectedQuote.set(null);  // clear the previous quote's details
    this.detailStatus.set('loading');

    this.detailSubscription = this.quotesService.getQuoteById(id).subscribe({
      next: (quote) => {
        this.selectedQuote.set(quote);
        this.detailStatus.set('success');
      },
      error: (err: AppError) => {
        this.detailError.set(err.userMessage ?? 'Could not load quote details. Please try again.');
        this.detailStatus.set(err.status === 404 ? 'notFound' : 'error');
      },
    });
  }
}
