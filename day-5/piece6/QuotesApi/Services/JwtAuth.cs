using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace QuotesApi.Services;

public static class JwtAuth
{
    private const string Issuer = "QuotesApi";

    public static void AddJwtAuth(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName));

        var configuredKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException("Set Jwt:SigningKey.");

        var keyBytes = Convert.FromBase64String(configuredKey);
        if (keyBytes.Length != 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must decode to 32 bytes.");
        }

        var key = new SymmetricSecurityKey(keyBytes);
        services.AddSingleton(key);

        const string combinedScheme = "QuotesApiJwt";
        const string entraScheme = "Entra";
        const string entraScope = "access_as_user";
        var internalScheme = JwtBearerDefaults.AuthenticationScheme;

        var tenantId = Guid.Parse(configuration["Entra:TenantId"]
            ?? throw new InvalidOperationException("Set Entra:TenantId."));

        var apiClientId = Guid.Parse(configuration["Entra:ApiClientId"]
            ?? throw new InvalidOperationException("Set Entra:ApiClientId."));

        var entraIssuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";

        services.AddAuthentication(combinedScheme)
            .AddJwtBearer(internalScheme)
            .AddJwtBearer(entraScheme, options =>
            {
                options.Authority = entraIssuer;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = entraIssuer,
                    ValidateAudience = true,
                    ValidAudience = apiClientId.ToString(),
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true
                };
            })
            .AddPolicyScheme(combinedScheme, "QuotesApi JWT authentication", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authorization = context.Request.Headers.Authorization.ToString();

                    if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        return internalScheme;
                    }

                    var token = authorization["Bearer ".Length..].Trim();
                    var reader = new JwtSecurityTokenHandler();

                    if (!reader.CanReadToken(token))
                    {
                        return internalScheme;
                    }

                    try
                    {
                        return reader.ReadJwtToken(token).Issuer == entraIssuer
                            ? entraScheme
                            : internalScheme;
                    }
                    catch (ArgumentException)
                    {
                        return internalScheme;
                    }
                };
            });

        // The Entra scheme downloads its metadata and signing keys over HTTP.
        // Use the resilient named client instead of the default backchannel.
        services.AddEntraMetadataHttpClient();
        services.AddOptions<JwtBearerOptions>(entraScheme)
            .Configure<IHttpClientFactory>((options, httpClientFactory) =>
                options.Backchannel = httpClientFactory.CreateClient(EntraMetadataHttpClient.Name));

        services.AddOptions<JwtBearerOptions>(internalScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                options.IncludeErrorDetails = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Value.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = key,
                    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
            });

        services.AddSingleton<IAuthorizationHandler, QuoteOwnerHandler>();
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim(JwtRegisteredClaimNames.Iss, Issuer) ||
                    (context.User.HasClaim(JwtRegisteredClaimNames.Iss, entraIssuer) &&
                     context.User.FindAll("scp").Any(claim =>
                         claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                             .Contains(entraScope, StringComparer.Ordinal))))
                .Build();
                options.AddPolicy("can-delete-quote", policy =>
                {
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new QuoteOwnerRequirement());
                });

                options.AddPolicy("can-create-quotes", policy =>
                {
                    policy.RequireAuthenticatedUser();
                    policy.RequireAssertion(context =>
                        !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value)
                        || !string.IsNullOrWhiteSpace(
                            context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value));
                });
        });
    }

    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/login", LoginAsync).AllowAnonymous();
        app.MapPost("/api/auth/refresh", RefreshAsync).AllowAnonymous();
        app.MapPost("/api/auth/logout", LogoutAsync).AllowAnonymous();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        QuotesDbContext db,
        SymmetricSecurityKey key,
        IOptions<JwtOptions> jwtOptions,
        CancellationToken cancellationToken)
    {
        var jwt = jwtOptions.Value;

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrEmpty(request.Password) ||
            System.Text.Encoding.UTF8.GetByteCount(request.Password) > 72)
        {
            return Results.Unauthorized();
        }

        var email = request.Email.Trim();
        var user = await db.Users.SingleOrDefaultAsync(
            user => user.Email == email, cancellationToken);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return Results.Unauthorized();
        }

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: jwt.Audience,
            claims: new[] { new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()) },
            expires: DateTime.UtcNow.Add(jwt.AccessTokenLifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        var refreshTokenBytes = RandomNumberGenerator.GetBytes(32);
        var refreshToken = Convert.ToBase64String(refreshTokenBytes);
        var refreshTokenHash = Convert.ToHexString(SHA256.HashData(refreshTokenBytes));

        db.RefreshTokens.Add(new RefreshToken
        {
            Token = refreshTokenHash,
            UserId = user.Id,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        });

        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(new
        {
            access_token = new JwtSecurityTokenHandler().WriteToken(token),
            refresh_token = refreshToken,
            expires_in = (int)jwt.AccessTokenLifetime.TotalSeconds
        });
    }

    private static async Task<IResult> RefreshAsync(
    RefreshRequest request,
    QuotesDbContext db,
    SymmetricSecurityKey key,
    IOptions<JwtOptions> jwtOptions,
    ILoggerFactory loggerFactory,
    CancellationToken cancellationToken)
    {
        var jwt = jwtOptions.Value;
        var tokenBytes = new byte[32];

        if (string.IsNullOrWhiteSpace(request.RefreshToken) ||
            !Convert.TryFromBase64String(request.RefreshToken, tokenBytes, out var bytesWritten) ||
            bytesWritten != tokenBytes.Length)
        {
            return Results.Unauthorized();
        }

        var tokenHash = Convert.ToHexString(SHA256.HashData(tokenBytes));
        var now = DateTime.UtcNow;

        var newTokenBytes = RandomNumberGenerator.GetBytes(32);
        var newTokenHash = Convert.ToHexString(SHA256.HashData(newTokenBytes));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var updated = await db.RefreshTokens
            .Where(token => token.Token == tokenHash &&
                            token.RevokedAt == null &&
                            token.ReplacedByToken == null &&
                            token.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAt, now)
                .SetProperty(token => token.ReplacedByToken, newTokenHash),
                cancellationToken);

        var previousToken = await db.RefreshTokens.SingleOrDefaultAsync(
            token => token.Token == tokenHash, cancellationToken);

        var reuseDetected = await HandleRefreshTokenReuseAsync(
            updated, previousToken, now,
            (hash, userId, token) => db.RefreshTokens.SingleOrDefaultAsync(
                replacement => replacement.Token == hash && replacement.UserId == userId, token),
            cancellationToken);

        if (updated == 0)
        {
            if (reuseDetected)
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                loggerFactory.CreateLogger(nameof(JwtAuth)).LogWarning(
                    "Refresh token reuse detected for user {UserId}. Token family revoked.",
                    previousToken!.UserId);
            }

            return Results.Unauthorized();
        }

        db.RefreshTokens.Add(new RefreshToken
        {
            Token = newTokenHash,
            UserId = previousToken!.UserId,
            ExpiresAt = now.AddDays(7)
        });

        var accessToken = new JwtSecurityToken(
            issuer: Issuer,
            audience: jwt.Audience,
            claims: new[]
            {
            new Claim(JwtRegisteredClaimNames.Sub, previousToken.UserId.ToString())
            },
            expires: now.Add(jwt.AccessTokenLifetime),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(new
        {
            access_token = new JwtSecurityTokenHandler().WriteToken(accessToken),
            refresh_token = Convert.ToBase64String(newTokenBytes),
            expires_in = (int)jwt.AccessTokenLifetime.TotalSeconds
        });
    }

    internal static async Task<bool> HandleRefreshTokenReuseAsync(
        int updated,
        RefreshToken? previousToken,
        DateTime now,
        Func<string, int, CancellationToken, Task<RefreshToken?>> findReplacement,
        CancellationToken cancellationToken)
    {
        if (updated != 0 || previousToken?.ReplacedByToken is null)
        {
            return false;
        }

        var userId = previousToken.UserId;
        string? nextHash = previousToken.ReplacedByToken;
        while (nextHash is not null)
        {
            var replacement = await findReplacement(nextHash, userId, cancellationToken);
            if (replacement is null)
            {
                break;
            }

            replacement.RevokedAt ??= now;
            nextHash = replacement.ReplacedByToken;
        }

        return true;
    }

    private static async Task<IResult> LogoutAsync(
    RefreshRequest request,
    QuotesDbContext db,
    CancellationToken cancellationToken)
    {
        var tokenBytes = new byte[32];

        if (string.IsNullOrWhiteSpace(request.RefreshToken) ||
            !Convert.TryFromBase64String(request.RefreshToken, tokenBytes, out var bytesWritten) ||
            bytesWritten != tokenBytes.Length)
        {
            return Results.BadRequest();
        }

        var tokenHash = Convert.ToHexString(SHA256.HashData(tokenBytes));
        var now = DateTime.UtcNow;

        await db.RefreshTokens
            .Where(token => token.Token == tokenHash && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAt, now),
                cancellationToken);

        return Results.NoContent();
    }
}

public sealed record LoginRequest(string? Email, string? Password);
public sealed record RefreshRequest(string? RefreshToken);