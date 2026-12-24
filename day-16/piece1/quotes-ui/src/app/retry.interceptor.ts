import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { retry, throwError, timer } from 'rxjs';

const MAX_RETRIES = 2;
const BASE_DELAY_MS = 500;

// Retries failed GET requests after 500 ms, then 1000 ms. Other methods are never repeated,
// because repeating a POST could create the same quote twice.
export const retryInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.method !== 'GET') {
    return next(req);
  }

  return next(req).pipe(
    retry({
      count: MAX_RETRIES,
      delay: (err: unknown, retryCount) =>
        isTransient(err) ? timer(BASE_DELAY_MS * 2 ** (retryCount - 1)) : throwError(() => err),
    }),
  );
};

// 0 = no response (network failure). A 4xx would fail the same way again, so it is not retried.
function isTransient(err: unknown): boolean {
  return err instanceof HttpErrorResponse && (err.status === 0 || err.status >= 500);
}
