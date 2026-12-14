using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetTracker.Infrastructure.Identity;

/// <summary>The login (ASP.NET Core Identity). Infrastructure only: the domain never sees it. Its id is the profile id.</summary>
public sealed class AppUser : IdentityUser<Guid>;

/// <summary>
/// One refresh token, stored only as a SHA-256 hash. Tokens of one sign-in share a family; presenting a token that
/// was already rotated or revoked revokes the whole family (reuse detection). Every token in a family expires at
/// the family's absolute cap.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid FamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public Guid? ReplacedById { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>The OAuth client this family was issued to; null for the app's own sign-ins.</summary>
    public string? ClientId { get; set; }

    /// <summary>The access-token audience for this family; null means the API audience.</summary>
    public string? Audience { get; set; }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.FamilyId);
        builder.HasIndex(t => t.UserId);
        builder.Property(t => t.ClientId).HasMaxLength(100);
        builder.Property(t => t.Audience).HasMaxLength(2000);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
