using BudgetTracker.Application.OAuth;
using BudgetTracker.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Infrastructure.OAuth;

internal sealed class OAuthClientStore(AppDbContext db) : IOAuthClientStore
{
    public async Task<OAuthClientInfo?> FindAsync(string clientId, CancellationToken cancellationToken)
    {
        var client = await db.OAuthClients.AsNoTracking().FirstOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
        return client is null ? null : new OAuthClientInfo(client.ClientId, client.ClientName, client.RedirectUris, client.SecretHash);
    }

    public void Add(OAuthClientInfo client, DateTimeOffset createdAt) =>
        db.OAuthClients.Add(new OAuthClient
        {
            ClientId = client.ClientId,
            ClientName = client.ClientName,
            RedirectUris = [.. client.RedirectUris],
            SecretHash = client.SecretHash,
            CreatedAt = createdAt,
        });
}
