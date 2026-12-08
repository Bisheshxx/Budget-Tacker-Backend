using System.Security.Cryptography;
using System.Text;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.OAuth;

/// <summary>
/// Authenticates the client at the token endpoint. A public client is identified by its id alone (PKCE protects the
/// code); a confidential one must also present its secret (<c>client_secret_post</c> or <c>client_secret_basic</c>).
/// </summary>
internal static class ClientAuthentication
{
    public static async Task<Result<OAuthClientInfo>> AuthenticateAsync(
        IOAuthClientStore clients, string? clientId, string? clientSecret, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(clientId) || clientId.Length > 100
            || await clients.FindAsync(clientId, cancellationToken) is not { } client)
        {
            return OAuthErrors.InvalidClient;
        }

        if (client.SecretHash is { } expected
            && (string.IsNullOrEmpty(clientSecret)
                || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(SecureTokens.Hash(clientSecret)), Encoding.ASCII.GetBytes(expected))))
        {
            return OAuthErrors.InvalidClient;
        }

        return client;
    }
}
