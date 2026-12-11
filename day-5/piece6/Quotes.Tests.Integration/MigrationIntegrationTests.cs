using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class MigrationIntegrationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task Startup_AppliesAllMigrationsAndLeavesNonePending()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        var applied = await db.Database.GetAppliedMigrationsAsync();
        var pending = await db.Database.GetPendingMigrationsAsync();
        var expected = new[]
        {
            "20261210041801_InitialCreate"
        };

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);
        Assert.Equal(expected, applied);
        Assert.Empty(pending);
    }
}
