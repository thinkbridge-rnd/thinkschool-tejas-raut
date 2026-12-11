# Day 4 — Piece 4: Serilog with Correlation IDs

## 1. Task objective

- Replace the default .NET logger with **Serilog** (console output).
- Use **structured logging** (named placeholders, not string interpolation).
- Attach the **same correlation ID** to every log written during one HTTP request.
- Set **log levels per category**: app code `Information`, ASP.NET Core `Warning`,
  EF Core SQL `Debug` only in Development.

## 2. What is Serilog and why use it?

**Serilog** is a logging library for .NET. It writes logs as **events with named properties**
rather than as plain text.

```csharp
_logger.LogInformation("Created quote {QuoteId}", quote.Id);   // structured
_logger.LogInformation($"Created quote {quote.Id}");            // plain string, avoid
```

Why use it:
- **Searchable logs**: `QuoteId` is stored as a real property, so you can filter on `QuoteId = 1002`.
- **Enrichment**: it can add extra properties, such as `CorrelationId`, to every log automatically.
- **Sinks**: the same logs can go to the console, a file, Seq or Application Insights by changing only the configuration.
- **Per-category levels**: it can cut noisy framework logs while keeping your own logs.

**Correlation ID**: a single ID shared by every log from one request. When many requests
run at once, you filter by this ID to see the full story of one request.

## 3. Modified files

### `QuotesApi/QuotesApi.csproj` (lines 21–22)
```xml
<PackageReference Include="Serilog.AspNetCore" Version="10.0.0" />
<PackageReference Include="Serilog.Sinks.Console" Version="6.1.2" />
```
- Adds Serilog for ASP.NET Core and the console sink.
- 10.0.0 matches .NET 10. Version 11.x pulls in .NET 11 packages, including a vulnerable `System.Text.Json`.

### `QuotesApi/Program.cs` (lines 3–4, 10–15, 25–32)
```csharp
using Serilog;
using Serilog.Context;

builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(builder.Configuration)   // levels come from appsettings
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()                         // picks up CorrelationId
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] [CorrelationId: {CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

app.Use(async (context, next) =>
{
    using (LogContext.PushProperty("CorrelationId", context.TraceIdentifier))
    {
        await next(context);       // the whole request runs inside the using block
    }
});
app.UseSerilogRequestLogging();    // one summary log per request
```
- **`AddSerilog(...)`** replaces the default logger with Serilog. It is registered **per host**
  rather than through the static `Log.Logger`, because the integration tests start many hosts
  and a static logger would fail with "logger already frozen".
- **`Enrich.FromLogContext()`** adds properties pushed to `LogContext` to every log.
- **Middleware**: pushes `HttpContext.TraceIdentifier` as `CorrelationId`, then **awaits** the
  rest of the pipeline. The property is removed only after the request finishes.
- It is placed **first** in the pipeline, so exception, request and endpoint logs all get the ID.
- **Why `CorrelationId` and not `TraceId`?** Serilog reserves `{TraceId}` for the .NET Activity
  trace ID, so a property named `TraceId` was hidden in the console.
- **`UseSerilogRequestLogging()`** writes one clean line per request, such as
  `HTTP POST /api/quotes responded 200`. It replaces the many noisy ASP.NET Core logs.

### `QuotesApi/appsettings.json` (lines 2–10)
```json
"Serilog": {
  "MinimumLevel": {
    "Default": "Information",
    "Override": {
      "Microsoft.AspNetCore": "Warning",
      "Microsoft.EntityFrameworkCore.Database.Command": "Warning"
    }
  }
}
```
- Replaces the old `Logging` section. App logs at Information; framework and SQL logs only from Warning up.

### `QuotesApi/appsettings.Development.json` (lines 2–8)
```json
"Serilog": {
  "MinimumLevel": {
    "Override": {
      "Microsoft.EntityFrameworkCore.Database.Command": "Debug"
    }
  }
}
```
- Shows the generated SQL **only in Development**, for debugging. Production stays quiet.

### `QuotesApi/controller/QuoteEndpoints.cs` (lines 70, 72–73)
```csharp
ILoggerFactory loggerFactory)
{
    loggerFactory.CreateLogger(nameof(QuoteEndpoints)).LogInformation(
        "Create quote request received for author {Author}", request.Author);
```
- One structured log at the start of `CreateQuoteAsync`. It logs only the author, nothing sensitive.

The existing structured log in `QuotesApi/service/QuoteService.cs:36`
(`"Created quote {QuoteId}"`) was kept unchanged.

## 4. Request flow (`POST /api/quotes`)

```
Client ──POST /api/quotes + JWT──▶ Kestrel
  1. Correlation middleware  → pushes CorrelationId = HttpContext.TraceIdentifier
  2. Serilog request logging → starts a timer
  3. Authentication / Authorization → checks the JWT and the "can-create-quotes" policy
  4. Endpoint CreateQuoteAsync      → LOG: "Create quote request received..."
  5. QuoteService.CreateAsync       → validates the quote, calls the repository
  6. QuoteRepository → EF Core      → INSERT into SQL Server
                                      LOG (Dev only): "Executing DbCommand" / "Executed DbCommand"
  7. QuoteService                   → LOG: "Created quote {QuoteId}"
  8. Endpoint returns 200 OK + quote JSON
  9. Serilog request logging        → LOG: "HTTP POST /api/quotes responded 200 in X ms"
 10. Middleware's using block ends  → CorrelationId removed from LogContext
```

Every log in steps 4–9 has the same `CorrelationId` because they all run inside the `using` block.

## 5. Five actual correlated log entries

From one real `POST /api/quotes` run in Development, which returned HTTP 200 and created quote 1002:

```
[16:27:54 INF] [CorrelationId: 0HNQMLHM7U656:00000001] QuoteEndpoints: Create quote request received for author Marcus Aurelius
[16:27:54 DBG] [CorrelationId: 0HNQMLHM7U656:00000001] Microsoft.EntityFrameworkCore.Database.Command: Executing DbCommand [Parameters=[@p0='?' (Size = 4000), @p1='?' (DbType = Boolean), @p2='?' (Size = 4000), @p3='?' (Size = 4000)], CommandType='Text', CommandTimeout='30']
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
INSERT INTO [Quotes] ([Author], [IsDeleted], [OwnerKey], [Text])
OUTPUT INSERTED.[Id]
VALUES (@p0, @p1, @p2, @p3);
[16:27:54 INF] [CorrelationId: 0HNQMLHM7U656:00000001] Microsoft.EntityFrameworkCore.Database.Command: Executed DbCommand (16ms) [Parameters=[@p0='?' (Size = 4000), @p1='?' (DbType = Boolean), @p2='?' (Size = 4000), @p3='?' (Size = 4000)], CommandType='Text', CommandTimeout='30']
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
INSERT INTO [Quotes] ([Author], [IsDeleted], [OwnerKey], [Text])
OUTPUT INSERTED.[Id]
VALUES (@p0, @p1, @p2, @p3);
[16:27:54 INF] [CorrelationId: 0HNQMLHM7U656:00000001] QuoteService: Created quote 1002
[16:27:54 INF] [CorrelationId: 0HNQMLHM7U656:00000001] Serilog.AspNetCore.RequestLoggingMiddleware: HTTP POST /api/quotes responded 200 in 155.0149 ms
```

| # | Source | What it tells us |
|---|---|---|
| 1 | `QuoteEndpoints` | The request reached the endpoint. `{Author}` is a structured property. |
| 2 | EF Core `Debug` | The SQL `INSERT` is about to run. Values are hidden (`'?'`), so no data leaks. Development only. |
| 3 | EF Core `Information` | The `INSERT` finished in 16 ms, which is useful for spotting slow queries. |
| 4 | `QuoteService` | Business result: quote `1002` was saved. `{QuoteId}` is a structured property. |
| 5 | Request logging | Final summary: method, path, status 200 and total time. |

**Key point:** all five lines share `CorrelationId: 0HNQMLHM7U656:00000001`. Filtering by that ID
shows the complete story of this one request, even with many requests running at once.
In Production, lines 2–3 are hidden because EF SQL logs are set to `Warning`.
