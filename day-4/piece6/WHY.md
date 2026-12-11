# Why make Quote a rich model?

Before this refactor, `Quote` had public setters for its properties. The endpoint checked for blank values, but another caller could skip those checks by calling the service directly. Now `Quote.Create(author, text)` checks that the author has 1 to 200 characters and the text has 1 to 1,000 characters. If either value is invalid, the factory returns a domain error, and the service saves only valid quotes.

For example, imagine adding a CSV importer that calls the quote service directly. If a row contains a quote with 1,001 characters, the old service would save it. Now the factory catches the error before the service calls the repository. The same limit applies to quotes from both the API and the importer.

The rich model also controls what can happen after a quote is created. The text stays fixed, so another part of the app cannot accidentally overwrite it. When someone deletes a quote, the model sets its `IsDeleted` flag. The row and its original text stay in SQLite, while normal API reads hide it.

This puts the rules in one place. A future caller gets the same checks automatically, even if it never goes through the HTTP endpoint.