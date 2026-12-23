// Matches one item of the JSON array returned by GET /api/quotes?page=&size=
export interface Quote {
  id: number;
  author: string;
  text: string;
  createdAt: string;
}

// Body of POST /api/quotes
export interface CreateQuoteRequest {
  author: string;
  text: string;
}
