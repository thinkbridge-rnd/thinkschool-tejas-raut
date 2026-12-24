import { Component, Injector, afterNextRender, inject, signal } from '@angular/core';
import {
  FieldTree,
  FormField,
  FormRoot,
  SchemaPath,
  ValidationError,
  form,
  readonly,
  validate,
} from '@angular/forms/signals';
import { firstValueFrom } from 'rxjs';
import { AppError } from './app-error';
import { CreateQuoteRequest } from './quote';
import { QuotesService } from './quotes.service';

type FieldName = 'author' | 'text';

// Same limits and messages as Quote.Create in the API.
const MAX_AUTHOR_LENGTH = 200;
const MAX_TEXT_LENGTH = 1000;

const FIELD_NAMES: readonly FieldName[] = ['author', 'text']; // in visual order

const EMPTY_QUOTE: CreateQuoteRequest = { author: '', text: '' };

// One rule for both checks. The built-in required() accepts "   ", and maxLength() also sets the
// native maxlength attribute, which would silently cut off long input instead of showing an error.
function quoteField(path: SchemaPath<string>, label: string, maxLength: number): void {
  validate(path, ({ value }) => {
    // White_Space matches .NET's IsNullOrWhiteSpace; trim() differs for U+0085 and U+FEFF.
    if (/^\p{White_Space}*$/u.test(value())) {
      return { kind: 'required', message: `${label} is required.` };
    }

    return value().length > maxLength
      ? { kind: 'maxLength', message: `${label} must be 1–${maxLength} characters.` }
      : undefined;
  });
}

@Component({
  selector: 'app-create-quote-form',
  imports: [FormField, FormRoot],
  templateUrl: './create-quote-form.html',
  styleUrl: './create-quote-form.css',
})

export class CreateQuoteForm {
  private readonly quotesService = inject(QuotesService);
  private readonly injector = inject(Injector);

  protected readonly statusMessage = signal('');
  protected readonly formError = signal('');

  // The form reads and writes this signal directly; it keeps no copy of the values.
  private readonly model = signal(EMPTY_QUOTE);

  protected readonly form = form(
    this.model,
    (path) => {
      quoteField(path.author, 'Author', MAX_AUTHOR_LENGTH);
      quoteField(path.text, 'Quote text', MAX_TEXT_LENGTH);
      readonly(path, ({ state }) => state.submitting());
    },
    {
      // On submit, Angular touches every field and ignores repeat submits while one is running.
      submission: {
        action: () => this.save(),
        onInvalid: () => {
          this.statusMessage.set('');
          this.formError.set('');
          this.focusFirstInvalidField();
        },
      },
    },
  );

  // The message to show for a field, or null while it is valid or untouched.
  protected fieldError(name: FieldName): string | null {
    const field = this.form[name]();

    return field.touched() ? (field.errors()[0]?.message ?? null) : null;
  }

  // Returned errors are attached to their fields; Angular clears each when its value next changes.
  private async save(): Promise<ValidationError.WithFieldTree[]> {
    this.formError.set('');
    this.statusMessage.set('Saving quote…');

    try {
      // Values are sent untrimmed: the API stores and measures them as typed.
      await firstValueFrom(this.quotesService.createQuote(this.model()));
      this.form().reset(EMPTY_QUOTE);
      this.statusMessage.set('Quote created successfully.');
      return [];
    } catch (err) {
      this.statusMessage.set('');
      return this.handleServerError(err as AppError);
    }
  }

  private handleServerError(err: AppError): ValidationError.WithFieldTree[] {
    const fieldErrors = err.status === 400 ? this.toFieldErrors(err.fieldErrors) : [];

    if (fieldErrors.length > 0) {
      this.focusFirstInvalidField();
      return fieldErrors;
    }

    switch (err.status) {
      case 400:
        this.formError.set('The quote was rejected as invalid. Please check it and try again.');
        break;
      case 401:
        this.formError.set('Quote not saved: your access token is missing or has expired.');
        break;
      case 403:
        this.formError.set('Quote not saved: you do not have permission to create quotes.');
        break;
      default:
        this.formError.set(err.userMessage ?? 'Could not save the quote. Please try again.');
    }

    return [];
  }

  // Attaches the API's `author` / `text` messages to their form fields.
  private toFieldErrors(errors: AppError['fieldErrors']): ValidationError.WithFieldTree[] {
    return FIELD_NAMES.flatMap((name) => {
      const message = errors[name]?.[0];
      const fieldTree: FieldTree<string> = this.form[name];

      return message ? [{ kind: 'server', message, fieldTree }] : [];
    });
  }

  // Waits for the render so the error linked by aria-describedby exists when focus arrives.
  private focusFirstInvalidField(): void {
    afterNextRender(
      () => {
        const field = this.form.author().invalid() ? this.form.author : this.form.text;
        field().focusBoundControl();
      },
      { injector: this.injector },
    );
  }
}
