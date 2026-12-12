using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Services;
using QuotesApi.Telemetry;
using Serilog;
using Serilog.Context;

var builder = WebApplication.CreateBuilder(args);

// Key Vault secret "AzureMonitor--ConnectionString" becomes config "AzureMonitor:ConnectionString",
// which UseAzureMonitor() reads by itself. Skipped when KeyVault:Uri is not set (e.g. tests).
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } keyVaultUri)
{
    builder.Configuration.AddAzureKeyVault(new Uri(keyVaultUri), new DefaultAzureCredential());
}

// UseAzureMonitor() throws without a connection string, so it is only enabled when one exists.
var useAzureMonitor = !string.IsNullOrEmpty(builder.Configuration["AzureMonitor:ConnectionString"]);

// Serilog writes the console itself; drop the default providers so that writeToProviders
// below forwards logs only to the OpenTelemetry logger (App Insights), without duplicate console lines.
builder.Logging.ClearProviders();

// Serilog is registered per host (not via the static Log.Logger), so every
// WebApplicationFactory in the tests gets its own logger.
builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] [CorrelationId: {CorrelationId}] [TraceId: {TraceId}] [SpanId: {SpanId}] {SourceContext}: {Message:lj}{NewLine}{Exception}"),
    writeToProviders: true);

// Tracing: incoming requests, database commands, outgoing HttpClient calls and the
// app's own spans, exported over OTLP (default endpoint http://localhost:4317).
var openTelemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(QuotesTelemetry.Name))
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(QuotesTelemetry.Name)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddOtlpExporter();

        // The Azure Monitor distro already traces SQL through its SqlClient instrumentation;
        // adding EF Core spans on top would record every query twice.
        if (!useAzureMonitor)
        {
            tracing.AddEntityFrameworkCoreInstrumentation();
        }
    });

// Adds the App Insights exporter for traces, metrics and logs alongside the OTLP (Jaeger) exporter.
if (useAzureMonitor)
{
    openTelemetry.UseAzureMonitor();
}

builder.Services.AddInfrastructure();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddJwtAuth(builder.Configuration);

var app = builder.Build();

// Attach HttpContext.TraceIdentifier as CorrelationId to every log written during the request.
// ("TraceId" is reserved by Serilog for the Activity trace id, so a distinct name is used.)
app.Use(async (context, next) =>
{
    using (LogContext.PushProperty("CorrelationId", context.TraceIdentifier))
    {
        await next(context);
    }
});
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();


app.MapAuthEndpoints();
app.MapQuoteEndpoints();
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
    await db.Database.MigrateAsync();
    await TestUserSeeder.SeedAsync(db, app.Environment, app.Configuration);
}

app.MapGet("/", () => "Hello World!");
app.MapCollectionEndpoints();
app.Run();

public partial class Program { }
