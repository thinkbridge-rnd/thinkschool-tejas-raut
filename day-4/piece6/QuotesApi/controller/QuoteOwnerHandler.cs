using Microsoft.AspNetCore.Authorization;

public sealed class QuoteOwnerHandler
    : AuthorizationHandler<QuoteOwnerRequirement, Quote>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        QuoteOwnerRequirement requirement,
        Quote quote)
    {
        var currentOwnerKey = QuoteEndpoints.GetOwnerKey(context.User);

        if (currentOwnerKey is not null &&
            string.Equals(quote.OwnerKey, currentOwnerKey, StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}