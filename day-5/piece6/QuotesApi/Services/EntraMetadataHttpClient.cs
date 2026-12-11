using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Services;

// Named HttpClient for the Entra JwtBearer backchannel (OpenID metadata + signing keys).
// Strategy order matters: the first strategy added is the outermost, so the 10 s timeout
// covers every retry attempt and backoff delay, and the circuit breaker sees each attempt.
public static class EntraMetadataHttpClient
{
    public const string Name = "EntraMetadata";

    public static IHttpClientBuilder AddEntraMetadataHttpClient(this IServiceCollection services)
    {
        var client = services.AddHttpClient(Name);

        client.AddResilienceHandler("entra-metadata", (pipeline, context) =>
        {
            var logger = context.ServiceProvider
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(EntraMetadataHttpClient));

            pipeline
                // Total timeout for the whole call, including retries.
                .AddTimeout(new HttpTimeoutStrategyOptions
                {
                    Timeout = TimeSpan.FromSeconds(10),
                    OnTimeout = args =>
                    {
                        logger.LogError(
                            "HTTP call timed out after {Timeout} including retries", args.Timeout);
                        return default;
                    }
                })
                // Retries 5xx, 408, 429, HttpRequestException and attempt timeouts.
                // Delays are about 0.5 s, 1 s, 2 s (with jitter), which fit inside the 10 s total.
                .AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = 3,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromMilliseconds(500),
                    OnRetry = args =>
                    {
                        logger.LogWarning(
                            args.Outcome.Exception,
                            "HTTP retry {Attempt} of {MaxAttempts} for {Uri} after {DelayMs} ms. Outcome: {Outcome}",
                            args.AttemptNumber + 1,
                            3,
                            args.Context.GetRequestMessage()?.RequestUri,
                            (int)args.RetryDelay.TotalMilliseconds,
                            args.Outcome.Result is { } response
                                ? $"{(int)response.StatusCode} {response.StatusCode}"
                                : args.Outcome.Exception?.GetType().Name);
                        return default;
                    }
                })
                // Opens when at least half of 5+ calls in a 30 s window fail.
                .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    MinimumThroughput = 5,
                    OnOpened = args =>
                    {
                        logger.LogError(
                            args.Outcome.Exception,
                            "Circuit opened for {BreakDuration}", args.BreakDuration);
                        return default;
                    }
                });
        });

        return client;
    }
}
