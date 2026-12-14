using System.Collections.Concurrent;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Auth;

namespace BudgetTracker.Infrastructure.Identity;

/// <summary>
/// In memory, like the realtime feed: the API runs as one instance, and a code lives 60 seconds, so a restart costs
/// at most one retried sign-in. Only the SHA-256 of each code is kept; removing the entry is what makes it single use.
/// </summary>
internal sealed class ExchangeCodeStore(TimeProvider clock) : IExchangeCodeStore
{
    private readonly ConcurrentDictionary<string, (Guid UserId, DateTimeOffset ExpiresAt)> _codes = new(StringComparer.Ordinal);

    public TimeSpan Lifetime { get; } = TimeSpan.FromSeconds(60);

    public string Issue(Guid userId)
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
        _codes[SecureTokens.Hash(code)] = (userId, now + Lifetime);
        return code;
    }

    public Guid? Redeem(string code) =>
        _codes.TryRemove(SecureTokens.Hash(code), out var entry) && entry.ExpiresAt > clock.GetUtcNow() ? entry.UserId : null;
}
