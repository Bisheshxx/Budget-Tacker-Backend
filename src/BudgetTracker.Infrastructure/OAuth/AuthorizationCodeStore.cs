using System.Collections.Concurrent;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.OAuth;

namespace BudgetTracker.Infrastructure.OAuth;

/// <summary>
/// In memory, like the exchange codes: the API runs as one instance and a code lives 60 seconds, so a restart costs
/// at most one retried authorization. Only the SHA-256 of each code is kept; removing the entry makes it single use.
/// </summary>
internal sealed class AuthorizationCodeStore(TimeProvider clock) : IAuthorizationCodeStore
{
    private readonly ConcurrentDictionary<string, (AuthorizationGrant Grant, DateTimeOffset ExpiresAt)> _codes = new(StringComparer.Ordinal);

    public TimeSpan Lifetime { get; } = TimeSpan.FromSeconds(60);

    public string Issue(AuthorizationGrant grant)
    {
        var now = clock.GetUtcNow();
        foreach (var (hash, entry) in _codes)
        {
            if (entry.ExpiresAt <= now)
            {
                _codes.TryRemove(hash, out _);
            }
        }

        var code = SecureTokens.New();
        _codes[SecureTokens.Hash(code)] = (grant, now + Lifetime);
        return code;
    }

    public AuthorizationGrant? Redeem(string code) =>
        _codes.TryRemove(SecureTokens.Hash(code), out var entry) && entry.ExpiresAt > clock.GetUtcNow() ? entry.Grant : null;
}
