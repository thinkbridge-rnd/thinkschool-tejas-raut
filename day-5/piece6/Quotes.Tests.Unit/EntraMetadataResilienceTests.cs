using System.Collections.Concurrent;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuotesApi.Services;
using Xunit.Abstractions;

namespace Quotes.Tests.Unit;

// The Entra metadata backchannel must survive a short outage: two 503s, then success.
public class EntraMetadataResilienceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task GetAsync_TransientFailuresThenSuccess_RetriesAndLogsEachRetry()
    {
        // Arrange
        var handler = new ScriptedHandler(
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.OK);
        var logs = new LogCollector();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(logs));
        services.AddEntraMetadataHttpClient()
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(EntraMetadataHttpClient.Name);

        // Act
        using var response = await client.GetAsync(
            "https://login.microsoftonline.com/tenant/v2.0/.well-known/openid-configuration");

        // Assert
        foreach (var entry in logs.Entries)
        {
            output.WriteLine(entry);
        }

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Calls.Should().Be(3);

        var retryLogs = logs.Entries.Where(entry => entry.Contains("HTTP retry")).ToList();
        retryLogs.Should().HaveCount(2);
        retryLogs[0].Should().StartWith("Warning").And.Contain("HTTP retry 1 of 3").And.Contain("503");
        retryLogs[1].Should().StartWith("Warning").And.Contain("HTTP retry 2 of 3").And.Contain("503");
    }

    private sealed class ScriptedHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => _calls;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _calls);
            var status = statuses[Math.Min(call, statuses.Length) - 1];
            return Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request });
        }
    }

    private sealed class LogCollector : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Enqueue($"{logLevel}: {formatter(state, exception)}");

        public void Dispose()
        {
        }
    }
}
