using Microsoft.EntityFrameworkCore;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<QuotesDbContext>(options =>
        {
            var connection = Environment.GetEnvironmentVariable("QUOTES_DB_CONNECTION")
                ?? throw new InvalidOperationException("Set QUOTES_DB_CONNECTION.");

            // QUOTES_DB_PROVIDER selects the database: SqlServer (default) or Sqlite.
            var provider = Environment.GetEnvironmentVariable("QUOTES_DB_PROVIDER");
            if (string.IsNullOrWhiteSpace(provider) ||
                provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlServer(connection);
            }
            else if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlite(connection);
            }
            else
            {
                throw new InvalidOperationException(
                    $"Unsupported QUOTES_DB_PROVIDER '{provider}'. Use SqlServer or Sqlite.");
            }
        });
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddTransient<QuoteService>();
        services.AddTransient<CollectionService>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddProblemDetails();
        return services;
    }
}
