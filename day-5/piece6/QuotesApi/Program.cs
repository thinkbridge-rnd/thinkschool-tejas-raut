using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Services;
using QuotesApi.Telemetry;
using Serilog;
using Serilog.Context;

var builder = WebApplication.CreateBuilder(args);

// Serilog is registered per host (not via the static Log.Logger), so every
// WebApplicationFactory in the tests gets its own logger.
builder.Services.AddSerilog((services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] [CorrelationId: {CorrelationId}] [TraceId: {TraceId}] [SpanId: {SpanId}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

// Tracing: incoming requests, EF Core commands, outgoing HttpClient calls and the
// app's own spans, exported over OTLP (default endpoint http://localhost:4317).
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(QuotesTelemetry.Name))
    .WithTracing(tracing => tracing
        .AddSource(QuotesTelemetry.Name)
        .AddAspNetCoreInstrumentation()
        .AddEntityFrameworkCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter());

builder.Services.AddInfrastructure();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddJwtAuth(builder.Configuration);
builder.Services.AddHealthChecks();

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
    // The migrations are SQL Server specific; SQLite (Azure deployment) creates the schema from the model.
    if (db.Database.IsSqlite())
    {
        await db.Database.EnsureCreatedAsync();
    }
    else
    {
        await db.Database.MigrateAsync();
    }
    await TestUserSeeder.SeedAsync(db, app.Environment, app.Configuration);
}

app.MapGet("/", () => "Hello World!");
app.MapCollectionEndpoints();
app.MapHealthChecks("/health");
app.Run();

public partial class Program { }
