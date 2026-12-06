namespace BudgetTracker.Application.Categories;

/// <summary>The editable fields, shared by create and update.</summary>
public interface ICategoryFields
{
    string Name { get; }

    string ColorHex { get; }

    string? Icon { get; }
}
