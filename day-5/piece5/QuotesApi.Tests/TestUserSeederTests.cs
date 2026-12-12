using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using QuotesApi.Services;

namespace QuotesApi.Tests;

// The seeder creates an account with a known password. It must never run outside Development,
// and it runs on every startup, so a second run must not fail or change the account.
public class TestUserSeederTests
{
    private const string Email = "test@quotes.local";

    [Theory]
    [InlineData("Production", "SeedPassword!")]
    [InlineData("Development", null)]
    public async Task SeedAsync_NotDevelopmentOrNoPassword_DoesNotCreateUser(
        string environmentName, string? password)
    {
        await using var connection = await OpenDatabaseAsync();
        await using var db = CreateContext(connection);

        await TestUserSeeder.SeedAsync(db, new FakeEnvironment(environmentName), Configuration(password));

        Assert.False(await db.Users.AnyAsync());
    }

    [Fact]
    public async Task SeedAsync_RunTwice_KeepsOneUserWithOriginalHash()
    {
        await using var connection = await OpenDatabaseAsync();
        var environment = new FakeEnvironment(Environments.Development);
        var configuration = Configuration("SeedPassword!");

        await using (var db = CreateContext(connection))
        {
            await TestUserSeeder.SeedAsync(db, environment, configuration);
        }
        string originalHash;
        await using (var db = CreateContext(connection))
        {
            originalHash = (await db.Users.SingleAsync(user => user.Email == Email)).PasswordHash;
            await TestUserSeeder.SeedAsync(db, environment, configuration);
        }

        await using var verify = CreateContext(connection);
        var user = await verify.Users.SingleAsync();
        Assert.Equal(Email, user.Email);
        Assert.Equal(originalHash, user.PasswordHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("SeedPassword!", user.PasswordHash));
    }

    private static async Task<SqliteConnection> OpenDatabaseAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateContext(connection);
        await db.Database.EnsureCreatedAsync();
        return connection;
    }

    private static QuotesDbContext CreateContext(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<QuotesDbContext>().UseSqlite(connection).Options);

    private static IConfiguration Configuration(string? password) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TestUser:Password"] = password })
            .Build();

    private sealed class FakeEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "QuotesApi";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
