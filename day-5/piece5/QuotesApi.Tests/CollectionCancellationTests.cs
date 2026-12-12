using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace QuotesApi.Tests;

public class CollectionCancellationTests
{
    [Fact]
    public async Task CreateCollection_CancelledRequest_StopsRepositoryAdd()
    {
        var timeout = TimeSpan.FromSeconds(10);
        var repository = new BlockingCollectionRepository();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        var keyBytes = RandomNumberGenerator.GetBytes(32);
        var signingKey = new SymmetricSecurityKey(keyBytes);
        builder.Configuration["Jwt:SigningKey"] = Convert.ToBase64String(keyBytes);
        builder.Configuration["Entra:TenantId"] = Guid.NewGuid().ToString();
        builder.Configuration["Entra:ApiClientId"] = Guid.NewGuid().ToString();

        builder.Services.AddInfrastructure();
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.RemoveAll<ICollectionRepository>();
        builder.Services.AddSingleton<ICollectionRepository>(repository);
        builder.Services.AddJwtAuth(builder.Configuration);

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCollectionEndpoints();
        await app.StartAsync();

        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single())
        };
        var token = new JwtSecurityToken(
            issuer: "QuotesApi",
            audience: "QuotesApi",
            claims: new[] { new Claim(JwtRegisteredClaimNames.Sub, "1") },
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                signingKey, SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        using var requestCancellation = new CancellationTokenSource();

        var request = client.PostAsJsonAsync(
            "/collections/",
            new { Name = "My Quotes", OwnerId = 1 },
            requestCancellation.Token);

        try
        {
            await repository.AddStarted.Task.WaitAsync(timeout);
            requestCancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                using var response = await request.WaitAsync(timeout);
            });

            var operationCompleted = await repository.AddOutcome.Task.WaitAsync(timeout);
            Assert.False(operationCompleted);
        }
        finally
        {
            repository.ReleaseAdd.TrySetResult(true);
        }
    }

    private sealed class BlockingCollectionRepository : ICollectionRepository
    {
        public TaskCompletionSource<bool> AddStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> ReleaseAdd { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<bool> AddOutcome { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task Add(Collection collection, CancellationToken cancellationToken)
        {
            AddStarted.TrySetResult(true);

            try
            {
                await ReleaseAdd.Task.WaitAsync(cancellationToken);
                AddOutcome.TrySetResult(true);
            }
            catch (OperationCanceledException)
            {
                AddOutcome.TrySetResult(false);
                throw;
            }
        }

        public Task<Collection?> GetById(int id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task Update(Collection collection, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}