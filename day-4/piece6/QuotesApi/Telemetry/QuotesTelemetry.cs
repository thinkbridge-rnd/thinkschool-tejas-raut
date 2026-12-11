using System.Diagnostics;

namespace QuotesApi.Telemetry;

// Source of the app's own spans. Program.cs registers it with AddSource(Name).
public static class QuotesTelemetry
{
    public const string Name = "QuotesApi";

    public static readonly ActivitySource Source = new(Name);
}
