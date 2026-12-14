using BudgetTracker.Application.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;

namespace BudgetTracker.Api.Http;

/// <summary>The actor, from the access token's <c>sub</c>. Never from a request body.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid Id =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : throw new InvalidOperationException("No authenticated user on this request.");
}
