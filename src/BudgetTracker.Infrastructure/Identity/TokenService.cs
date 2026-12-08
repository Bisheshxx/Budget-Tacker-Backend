using System.Security.Claims;
using System.Text;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace BudgetTracker.Infrastructure.Identity;

/// <summary>Access-token settings. The signing key is a secret: user-secrets locally, environment in deployment.</summary>
public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "budget-tracker-api";

    public string Audience { get; set; } = "budget-tracker";

    /// <summary>HMAC-SHA256 key, at least 32 bytes of UTF-8.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Absolute cap for one sign-in's refresh-token family (rotation never extends it).</summary>
    public int RefreshTokenDays { get; set; } = 60;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(SigningKey));
}

internal sealed class TokenService(AppDbContext db, IOptions<JwtOptions> options, TimeProvider clock) : ITokenService
{
    private static readonly JsonWebTokenHandler Handler = new();

    public Task<AuthTokensResponse> IssueAsync(AuthUserResponse user, TokenClient? client, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var refresh = NewRefreshToken(user.Id, Guid.CreateVersion7(), now, now.AddDays(options.Value.RefreshTokenDays), client);
        return Task.FromResult(Tokens(user, refresh, now, client?.Audience));
    }

    public async Task<Result<AuthTokensResponse>> RefreshAsync(string refreshToken, string? clientId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var hash = SecureTokens.Hash(refreshToken);
        var current = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        // Another client's token (or an app token at the OAuth endpoint, or the reverse) is simply unknown here.
        if (current is null || !string.Equals(current.ClientId, clientId, StringComparison.Ordinal))
        {
            return AuthErrors.RefreshInvalid;
        }

        if (current.RevokedAt is not null || current.ReplacedById is not null)
        {
            await RevokeFamilyAsync(current.FamilyId, now, cancellationToken);
            return AuthErrors.RefreshReuseDetected;
        }

        if (current.ExpiresAt <= now)
        {
            return AuthErrors.RefreshInvalid;
        }

        // Rotate atomically: exactly one caller can consume a token. A concurrent loser is treated as reuse.
        var nextId = Guid.CreateVersion7();
        var consumed = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null && t.ReplacedById == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedById, nextId).SetProperty(t => t.RevokedAt, now), cancellationToken);
        if (consumed == 0)
        {
            await RevokeFamilyAsync(current.FamilyId, now, cancellationToken);
            return AuthErrors.RefreshReuseDetected;
        }

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == current.UserId)
            .Select(u => new AuthUserResponse(u.Id, u.Email))
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return AuthErrors.RefreshInvalid;
        }

        var client = current.ClientId is null ? null : new TokenClient(current.ClientId, current.Audience ?? options.Value.Audience);
        var next = NewRefreshToken(current.UserId, current.FamilyId, now, current.ExpiresAt, client, nextId);
        return Tokens(user, next, now, current.Audience);
    }

    public async Task RevokeFamilyAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = SecureTokens.Hash(refreshToken);
        var family = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.TokenHash == hash)
            .Select(t => (Guid?)t.FamilyId)
            .FirstOrDefaultAsync(cancellationToken);
        if (family is { } id)
        {
            await RevokeFamilyAsync(id, clock.GetUtcNow(), cancellationToken);
        }
    }

    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    /// <summary>Adds the row to the unit of work (saved when the command succeeds) and returns the plain token.</summary>
    private string NewRefreshToken(Guid userId, Guid familyId, DateTimeOffset now, DateTimeOffset expiresAt, TokenClient? client, Guid? id = null)
    {
        var token = SecureTokens.New();
        db.RefreshTokens.Add(new RefreshToken
        {
            Id = id ?? Guid.CreateVersion7(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = SecureTokens.Hash(token),
            CreatedAt = now,
            ExpiresAt = expiresAt,
            ClientId = client?.ClientId,
            Audience = client?.Audience,
        });
        return token;
    }

    /// <summary><paramref name="audience"/> null means the API audience.</summary>
    private AuthTokensResponse Tokens(AuthUserResponse user, string refreshToken, DateTimeOffset now, string? audience)
    {
        var jwt = options.Value;
        var lifetime = TimeSpan.FromMinutes(jwt.AccessTokenMinutes);
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
        };
        if (user.Email is not null)
        {
            claims[JwtRegisteredClaimNames.Email] = user.Email;
        }

        var access = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = audience ?? jwt.Audience,
            Claims = claims,
            Subject = new ClaimsIdentity(),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + lifetime).UtcDateTime,
            SigningCredentials = new SigningCredentials(jwt.Key(), SecurityAlgorithms.HmacSha256),
        });

        return new AuthTokensResponse(access, (int)lifetime.TotalSeconds, refreshToken, user);
    }
}
