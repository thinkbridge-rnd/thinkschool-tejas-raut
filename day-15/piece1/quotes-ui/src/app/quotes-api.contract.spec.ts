// Characterization tests: record how the real Quotes API behaves today.
// The API must be running on http://localhost:5205 (same target as proxy.conf.js).
// fetch is used directly, so no application code or interceptor can change the response.
import { describe, expect, it } from 'vitest';

const QUOTES_URL = 'http://localhost:5205/api/quotes';

describe('Quotes API contract', () => {
  it('GET /api/quotes?page=1&size=10 returns 200 with an array of quotes', async () => {
    const response = await fetch(`${QUOTES_URL}?page=1&size=10`);

    expect(response.status).toBe(200);
    expect(response.headers.get('content-type')).toContain('application/json');

    const quotes = await response.json();

    expect(Array.isArray(quotes)).toBe(true);
    // An empty array would make the per-quote checks below pass without checking anything.
    expect(quotes.length).toBeGreaterThan(0);
    expect(quotes.length).toBeLessThanOrEqual(10);

    for (const quote of quotes) {
      // toStrictEqual also fails if the API adds, removes or renames a property.
      expect(quote).toStrictEqual({
        id: expect.any(Number),
        author: expect.any(String),
        text: expect.any(String),
        createdAt: expect.any(String),
      });
      expect(Number.isInteger(quote.id)).toBe(true);
      // ISO 8601 date-time, e.g. 2026-12-18T06:09:14.1988029
      expect(quote.createdAt).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}/);
    }
  });

  it('GET /api/quotes?page=1&size=0 returns 400 with ValidationProblemDetails', async () => {
    const response = await fetch(`${QUOTES_URL}?page=1&size=0`);

    expect(response.status).toBe(400);
    expect(response.headers.get('content-type')).toContain('application/problem+json');

    expect(await response.json()).toStrictEqual({
      type: 'https://tools.ietf.org/html/rfc9110#section-15.5.1',
      title: 'One or more validation errors occurred.',
      status: 400,
      errors: { size: ['Size must be a positive integer.'] },
      traceId: expect.any(String), // different for every request
    });
  });
});
