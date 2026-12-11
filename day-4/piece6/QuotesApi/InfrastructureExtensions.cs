using Microsoft.EntityFrameworkCore;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlServer(
            Environment.GetEnvironmentVariable("QUOTES_DB_CONNECTION")
            ?? throw new InvalidOperationException("Set QUOTES_DB_CONNECTION.")));
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddTransient<QuoteService>();
        services.AddTransient<CollectionService>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddProblemDetails();
        return services;
    }
}