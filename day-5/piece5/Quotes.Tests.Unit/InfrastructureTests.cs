using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Unit;

// Every API test replaces the DbContext options, so the production connection setup never runs
// there. AddInfrastructure reads a process environment variable, so these tests must set it and
// restore it. Only this class touches the variable in this test assembly.
public class InfrastructureTests
{
    private const string Variable = "QUOTES_DB_CONNECTION";

    [Fact]
    public void AddInfrastructure_WithoutConnectionVariable_ThrowsClearError()
    {
        WithVariable(null, () =>
        {
            // Arrange
            using var provider = new ServiceCollection().AddInfrastructure().BuildServiceProvider();
            using var scope = provider.CreateScope();

            // Act
            Action act = () => scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

            // Assert
            act.Should().Throw<InvalidOperationException>().WithMessage("Set QUOTES_DB_CONNECTION.");
        });
    }

    [Fact]
    public void AddInfrastructure_WithConnectionVariable_UsesSqlServerWithThatConnection()
    {
        const string connection = "Server=localhost;Database=QuotesUnitTest;Trusted_Connection=True";

        WithVariable(connection, () =>
        {
            // Arrange
            using var provider = new ServiceCollection().AddInfrastructure().BuildServiceProvider();
            using var scope = provider.CreateScope();

            // Act
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

            // Assert (no connection is opened)
            db.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.SqlServer");
            var used = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
            used.DataSource.Should().Be("localhost");
            used.InitialCatalog.Should().Be("QuotesUnitTest");
        });
    }

    [Fact]
    public void AddInfrastructure_WithSqliteProvider_UsesSqliteWithThatConnection()
    {
        const string connection = "Data Source=/tmp/quotes-unit-test.db";
        var previousProvider = Environment.GetEnvironmentVariable("QUOTES_DB_PROVIDER");

        try
        {
            Environment.SetEnvironmentVariable("QUOTES_DB_PROVIDER", "Sqlite");
            WithVariable(connection, () =>
            {
                // Arrange
                using var provider = new ServiceCollection().AddInfrastructure().BuildServiceProvider();
                using var scope = provider.CreateScope();

                // Act
                var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

                // Assert (no connection is opened)
                db.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.Sqlite");
                db.Database.GetConnectionString().Should().Be(connection);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("QUOTES_DB_PROVIDER", previousProvider);
        }
    }

    private static void WithVariable(string? value, Action test)
    {
        var previous = Environment.GetEnvironmentVariable(Variable);
        try
        {
            Environment.SetEnvironmentVariable(Variable, value);
            test();
        }
        finally
        {
            Environment.SetEnvironmentVariable(Variable, previous);
        }
    }
}
