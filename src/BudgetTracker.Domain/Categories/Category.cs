using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Domain.Categories;

/// <summary>
/// A label for transactions and templates. System categories (no household) are seeded, global and read-only;
/// custom ones belong to one household, with a name unique within it.
/// </summary>
public sealed class Category : AggregateRoot<Guid>
{
    private Category()
    {
    }

    private Category(Guid id, Guid? householdId, string name, string colorHex, string? icon, bool isSystem, DateTimeOffset now)
        : base(id)
    {
        HouseholdId = householdId;
        Name = name;
        ColorHex = colorHex;
        Icon = icon;
        IsSystem = isSystem;
        CreatedAt = now;
    }

    /// <summary>Null for a system category.</summary>
    public Guid? HouseholdId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string ColorHex { get; private set; } = string.Empty;

    /// <summary>A lucide icon name, or null.</summary>
    public string? Icon { get; private set; }

    public bool IsSystem { get; private set; }

    public bool IsDefault { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Category CreateCustom(Guid id, Guid householdId, string name, string colorHex, string? icon, DateTimeOffset now) =>
        new(id, householdId, name.Trim(), colorHex, Normalize(icon), isSystem: false, now);

    /// <summary>Only for the seed data.</summary>
    public static Category System(Guid id, string name, string colorHex, string icon, DateTimeOffset createdAt) =>
        new(id, householdId: null, name, colorHex, icon, isSystem: true, createdAt);

    public Result Update(string name, string colorHex, string? icon)
    {
        if (IsSystem)
        {
            return Result.Failure(CategoryErrors.SystemReadonly);
        }

        Name = name.Trim();
        ColorHex = colorHex;
        Icon = Normalize(icon);
        return Result.Success();
    }

    /// <summary>A category may be used by a household's rows when it is a system one or that household's own.</summary>
    public bool IsAvailableTo(Guid householdId) => IsSystem || HouseholdId == householdId;

    private static string? Normalize(string? icon) => string.IsNullOrWhiteSpace(icon) ? null : icon.Trim();
}
