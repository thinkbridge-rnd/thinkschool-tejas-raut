import { HttpErrorResponse } from '@angular/common/http';

// Error body of the API (application/problem+json).
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
}

// Adds the messages per field, e.g. { size: ['Size must be a positive integer.'] }.
export interface ValidationProblemDetails extends ProblemDetails {
  errors: Record<string, string[]>;
}

// The only HTTP error type the components see; errorInterceptor creates it.
export class AppError extends Error {
  override readonly name = 'AppError';

  constructor(
    readonly status: number, // 0 when no response was received
    readonly userMessage: string | null, // set for 4xx only; callers supply their own fallback
    readonly problem: ProblemDetails | null, // null when the body is empty or not a JSON object
    readonly fieldErrors: Partial<Record<string, string[]>>, // empty unless validation failed
  ) {
    super(problem?.title ?? `Request failed with status ${status}`);
  }
}

export function toAppError(err: HttpErrorResponse): AppError {
  const problem = isObject(err.error) ? (err.error as ProblemDetails) : null;
  const fieldErrors = problem && isValidationProblem(problem) ? problem.errors : {};

  return new AppError(err.status, toUserMessage(err.status, fieldErrors), problem, fieldErrors);
}

function toUserMessage(status: number, fieldErrors: Record<string, string[]>): string | null {
  if (status < 400 || status >= 500) {
    return null;
  }

  // The API writes its validation messages for users. `title` and `detail` can be technical.
  const validationMessages = Object.values(fieldErrors).flat();
  if (validationMessages.length > 0) {
    return validationMessages.join(' ');
  }

  switch (status) {
    case 401:
      return 'Your access token is missing or has expired.';
    case 403:
      return 'You do not have permission to do this.';
    case 404:
      return 'The requested item was not found.';
    default:
      return 'The request could not be completed. Please check it and try again.';
  }
}

function isValidationProblem(problem: ProblemDetails): problem is ValidationProblemDetails {
  return isObject((problem as Partial<ValidationProblemDetails>).errors);
}

function isObject(value: unknown): value is object {
  return typeof value === 'object' && value !== null;
}
