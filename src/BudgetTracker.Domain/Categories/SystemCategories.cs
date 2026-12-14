namespace BudgetTracker.Domain.Categories;

/// <summary>The seeded global categories (from the Supabase seed). Fixed ids so the seed migration is stable.</summary>
public static class SystemCategories
{
    public static readonly DateTimeOffset SeededAt = new(2026, 6, 11, 0, 0, 0, TimeSpan.Zero);

    public static IReadOnlyList<Category> All { get; } =
    [
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000001"), "Housing", "#378ADD", "home", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000002"), "Food", "#639922", "utensils", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000003"), "Transport", "#BA7517", "car", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000004"), "Health", "#D4537E", "heart", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000005"), "Entertainment", "#7F77DD", "tv", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000006"), "Uncategorized", "#888780", "tag", SeededAt),
        Category.System(new Guid("0195c0de-0000-7000-8000-000000000007"), "Income", "#2BB3A3", "banknote", SeededAt),
    ];
}
