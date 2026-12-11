# Day 5 — Piece 6: Polly Resilience for HTTP Calls

## 1. Task objective

**Goal:** Make the API's outbound HTTP calls survive short, temporary failures by using
`Microsoft.Extensions.Http.Resilience` (built on Polly):

- 3 retries with exponential backoff and jitter
- a circuit breaker: 50% failure ratio over a 30-second sampling window (minimum 5 calls)
- a **total** timeout of 10 seconds that includes all retries
- a log line for every retry, and no failure silently swallowed
- one test that forces a transient failure and proves the retry happened and was logged

**Which HTTP call?** Our own code makes no outbound HTTP calls. The one real outbound
call is made by the **Entra ID JwtBearer scheme**. Because `Authority` is set, the
first time an Entra token arrives the API downloads:

- `GET https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration`
- `GET .../discovery/v2.0/keys` (the public signing keys)

If Entra or the network has a short problem during that download, every Entra-token
request fails with 401. That is the call we protect. No new feature was added.

---

## 2. What Polly is and why we use it

| Term | Simple meaning |
|---|---|
| **Polly** | A .NET library for *resilience*: handling failures of things we don't control (networks, other services). |
| **Microsoft.Extensions.Http.Resilience** | Microsoft's package that plugs Polly into `IHttpClientFactory` with HTTP-aware defaults. |
| **Transient failure** | A temporary failure that is likely to succeed if tried again: 5xx, 408, 429, a dropped connection. |
| **Retry** | Try again after a delay. |
| **Exponential backoff** | Each wait is longer: ~0.5 s → 1 s → 2 s. Gives the other side time to recover. |
| **Jitter** | Random variation in each wait, so many clients don't retry at the same moment ("thundering herd"). |
| **Circuit breaker** | If too many calls fail, stop calling for a while and fail fast. Protects both sides. States: Closed → Open → Half-Open. |
| **Timeout** | Upper limit on how long the caller waits. |

**Why use it?** Without it, one network blip becomes a user-facing error. With it,
short blips are hidden by retries, and long outages fail fast and are clearly logged
instead of hanging or hammering a struggling service.

**Why `IHttpClientFactory` / `AddHttpClient`?** It manages handler lifetimes (no
socket exhaustion, DNS refresh) and lets us attach handlers such as the resilience
handler to a named client.

---

## 3. Files changed

| File | Change |
|---|---|
| `QuotesApi/QuotesApi.csproj` | Added `Microsoft.Extensions.Http.Resilience` 10.11.1 |
| `QuotesApi/Services/EntraMetadataHttpClient.cs` | **New.** Named `HttpClient` + resilience pipeline |
| `QuotesApi/Services/JwtAuth.cs` | Entra scheme now uses that client as its backchannel |
| `Quotes.Tests.Unit/EntraMetadataResilienceTests.cs` | **New.** Transient-failure test |

### Named client + resilience handler (`EntraMetadataHttpClient.cs`)

```csharp
var client = services.AddHttpClient(Name);   // Name = "EntraMetadata"

client.AddResilienceHandler("entra-metadata", (pipeline, context) =>
{
    var logger = context.ServiceProvider.GetRequiredService<ILoggerFactory>()
        .CreateLogger(typeof(EntraMetadataHttpClient));

    pipeline
        .AddTimeout(new HttpTimeoutStrategyOptions
        {
            Timeout = TimeSpan.FromSeconds(10),            // total, including retries
            OnTimeout = args => { logger.LogError(...); return default; }
        })
        .AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 3,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = TimeSpan.FromMilliseconds(500),        // ~0.5 s, 1 s, 2 s
            OnRetry = args => { logger.LogWarning("HTTP retry {Attempt} of {MaxAttempts} ..."); return default; }
        })
        .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            MinimumThroughput = 5,
            OnOpened = args => { logger.LogError(...); return default; }
        });
});
```

### Wiring into the Entra scheme (`JwtAuth.cs`)

```csharp
services.AddEntraMetadataHttpClient();
services.AddOptions<JwtBearerOptions>(entraScheme)
    .Configure<IHttpClientFactory>((options, httpClientFactory) =>
        options.Backchannel = httpClientFactory.CreateClient(EntraMetadataHttpClient.Name));
```

`Configure` (not `PostConfigure`) is used so JwtBearer's own post-configure step sees
our client when it builds its `ConfigurationManager`.

### Key decisions

| Decision | Why |
|---|---|
| **Order: Timeout → Retry → Circuit breaker** | The first strategy added is the **outermost**. The timeout wraps everything, so 10 s covers all attempts *and* delays. If it were inside the retry it would be a per-attempt timeout (worst case 4 × 10 s + delays). The breaker is innermost so it counts every single attempt. |
| **Delay 500 ms (not the 2 s default)** | With 2 s the waits would be ~2 + 4 + 8 = 14 s, more than the 10 s total, so the last retries could never happen. |
| **`MinimumThroughput = 5`** | The default is 100 calls per window. Metadata calls are rare, so with 100 the breaker would never open. |
| **Default `ShouldHandle`** | Retries 5xx, 408, 429, `HttpRequestException`, timeouts. A 4xx (e.g. 400, 404) is a real error and is **not** retried. |
| **No fallback strategy** | Failures are never swallowed. After the last retry the caller gets the last 5xx response or the exception (`BrokenCircuitException`, `TimeoutRejectedException`). IdentityModel then fails with IDX20803, JwtBearer logs it, and the request gets 401. |

---

## 4. Overall execution flow

```
POST /api/quotes   (Bearer token, iss = Entra)
 → CorrelationId middleware → Serilog request logging → UseAuthentication
 → "QuotesApiJwt" policy scheme picks "Entra"
 → JwtBearerHandler → ConfigurationManager (cached; network only on first use/refresh)
 → HttpClient "EntraMetadata"
     → Timeout (10 s total)
       → Retry (3×, exponential + jitter, logs each retry)
         → Circuit breaker (50% / 30 s / min 5)
           → SocketsHttpHandler (+ OpenTelemetry span) → login.microsoftonline.com
 → token signature, issuer, audience validated → authorization → endpoint

Failure path: retries exhausted / circuit open / timeout
 → exception or 5xx reaches IdentityModel → error logged → 401. Nothing hidden.
```

---

## 5. Test

`EntraMetadataResilienceTests.GetAsync_TransientFailuresThenSuccess_RetriesAndLogsEachRetry`

- Builds a `ServiceCollection`, calls the **real** `AddEntraMetadataHttpClient()`, and
  replaces only the primary (network) handler with a stub that returns **503, 503, 200**.
- A tiny in-test logger provider captures logs (no extra package).
- Asserts: final status **200**, stub called **3** times, two Warning logs
  `HTTP retry 1 of 3` and `HTTP retry 2 of 3`.

Actual log output from the run:

```
Information: Start processing HTTP request GET https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration
Information: Received HTTP response headers after 0.2142ms - 503
Warning: Resilience event occurred. EventName: 'OnRetry', Source: 'EntraMetadata-entra-metadata//Retry', Result: '503'
Warning: HTTP retry 1 of 3 for https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration after 129 ms. Outcome: 503 ServiceUnavailable
Information: Received HTTP response headers after 0.0218ms - 503
Warning: Resilience event occurred. EventName: 'OnRetry', Source: 'EntraMetadata-entra-metadata//Retry', Result: '503'
Warning: HTTP retry 2 of 3 for https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration after 904 ms. Outcome: 503 ServiceUnavailable
Information: Received HTTP response headers after 0.0068ms - 200
Information: End processing HTTP request after 1440.278ms - 200
```

The different delays (129 ms, 904 ms) show **jitter** on top of exponential growth.
Polly also writes its own `Resilience event occurred` telemetry; our `HTTP retry ...`
line is the one the test checks.

Results: build 0 warnings / 0 errors; new test passed; all suites green
(Unit 52, QuotesApi.Tests 20, Domain 7, Integration 44). No vulnerable packages.

---

## 6. What we learned and achieved

- Found the real outbound HTTP dependency (Entra metadata) instead of inventing one.
- Resilience is added **declaratively** at the `HttpClient` level, so calling code
  (JwtBearer) needs no change.
- **Strategy order is behaviour:** outermost timeout = total timeout; innermost
  breaker = counts each attempt.
- Defaults must be checked against the real traffic: 2 s base delay and
  `MinimumThroughput = 100` would both have made the policy useless here.
- Retry only **transient** errors; a 400 retried three times is still a 400.
- Resilience must not hide failures: every retry is logged, and the final failure
  still reaches the caller and is logged.

**Interview one-liner:** "I put a Polly pipeline (via `AddResilienceHandler`) on the
named `HttpClient` used by the Entra JwtBearer backchannel: a 10-second total timeout
outermost, then 3 exponential retries with jitter that log every attempt, then a
50%/30 s circuit breaker. No fallback, so failures still surface, and a unit test with a
stub handler proves two 503s are retried, logged, and end in a 200."
