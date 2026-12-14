using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetTracker.Infrastructure.OAuth;

/// <summary>A dynamically registered OAuth client (RFC 7591), such as Claude. Public clients have no secret.</summary>
public sealed class OAuthClient
{
    public string ClientId { get; set; } = string.Empty;

    public string? ClientName { get; set; }

    public List<string> RedirectUris { get; set; } = [];

    /// <summary>SHA-256 of the client secret, for confidential clients only.</summary>
    public string? SecretHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OAuthClientConfiguration : IEntityTypeConfiguration<OAuthClient>
{
    public void Configure(EntityTypeBuilder<OAuthClient> builder)
    {
        builder.ToTable("oauth_clients");
        builder.HasKey(c => c.ClientId);
        builder.Property(c => c.ClientId).HasMaxLength(100);
        builder.Property(c => c.ClientName).HasMaxLength(200);
        builder.Property(c => c.SecretHash).HasMaxLength(64);
        builder.Property(c => c.RedirectUris).IsRequired();
    }
}
