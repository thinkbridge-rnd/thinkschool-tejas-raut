namespace QuotesApi.Services;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Audience { get; set; } = "QuotesApi";
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);
}
