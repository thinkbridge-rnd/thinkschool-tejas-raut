# Apllication Insigths Setup 


using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } keyVaultUri)
{
    builder.Configuration.AddAzureKeyVault(
        new Uri(keyVaultUri), new DefaultAzureCredential());
}

var useAzureMonitor = !string.IsNullOrEmpty(
    builder.Configuration["AzureMonitor:ConnectionString"]);

builder.Logging.ClearProviders();

builder.Services.AddSerilog((services, loggerConfiguration) =>
    loggerConfiguration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] [CorrelationId: {CorrelationId}] [TraceId: {TraceId}] [SpanId: {SpanId}] {SourceContext}: {Message:lj}{NewLine}{Exception}"),
    writeToProviders: true);

var openTelemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService(QuotesTelemetry.Name))
    .WithTracing(tracing =>
    {
        tracing
            .AddSource(QuotesTelemetry.Name)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddOtlpExporter();

        if (!useAzureMonitor)
        {
            tracing.AddEntityFrameworkCoreInstrumentation();
        }
    });

if (useAzureMonitor)
{
    openTelemetry.UseAzureMonitor();
}


# KQL Query 

requests
| where timestamp > ago(1h)
| top 10 by duration desc
| project timestamp, name, resultCode, duration, operation_Id