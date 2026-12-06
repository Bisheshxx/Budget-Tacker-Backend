using System.Linq.Expressions;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Application.Abstractions.Persistence;
using BudgetTracker.Domain.Categories;
using BudgetTracker.Domain.Households;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace BudgetTracker.Application.Categories;

/// <summary>A category on the wire. <c>HouseholdId</c> is null for system categories (the port's old <c>userId</c>).</summary>
public sealed record CategoryResponse(
    Guid Id,
    Guid? HouseholdId,
    string Name,
    string ColorHex,
    string? Icon,
    bool IsSystem,
    bool IsDefault,
    DateTimeOffset CreatedAt)
{
    internal static readonly Expression<Func<Category, CategoryResponse>> Projection = c =>
        new CategoryResponse(c.Id, c.HouseholdId, c.Name, c.ColorHex, c.Icon, c.IsSystem, c.IsDefault, c.CreatedAt);

    private static readonly Func<Category, CategoryResponse> Map = Projection.Compile();

    internal static CategoryResponse From(Category c) => Map(c);
}

/// <summary>The editable fields, shared by create and update.</summary>
public interface ICategoryFields
{
    string Name { get; }

    string ColorHex { get; }

    string? Icon { get; }
}

internal static class CategoryValidation
{
    public static void AddFieldRules<T>(this AbstractValidator<T> validator)
        where T : ICategoryFields
    {
        validator.RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Enter a name.")
            .MaximumLength(50);
        validator.RuleFor(x => x.ColorHex).NotEmpty().Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Use a colour such as #3b82f6.");
        validator.RuleFor(x => x.Icon).MaximumLength(50);
    }
}

// ---- list -------------------------------------------------------------------

/// <summary>System categories plus the household's own, name-ordered.</summary>
public sealed record ListCategoriesQuery(Guid HouseholdId) : IQuery<Result<IReadOnlyList<CategoryResponse>>>;

internal sealed class ListCategoriesHandler(IReadDb db) : IQueryHandler<ListCategoriesQuery, Result<IReadOnlyList<CategoryResponse>>>
{
    public async ValueTask<Result<IReadOnlyList<CategoryResponse>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken)
    {
        List<CategoryResponse> categories = await db.Categories
            .Where(c => c.IsSystem || c.HouseholdId == query.HouseholdId)
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Select(CategoryResponse.Projection)
            .ToListAsync(cancellationToken);
        return categories;
    }
}

// ---- page -------------------------------------------------------------------

/// <summary>Newest-created first, keyset on <c>(createdAt, id)</c>.</summary>
public sealed record ListCategoriesPageQuery(Guid HouseholdId, int Limit, string? Cursor) : IQuery<Result<Page<CategoryResponse>>>;

internal sealed class ListCategoriesPageValidator : AbstractValidator<ListCategoriesPageQuery>
{
    public ListCategoriesPageValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, Paging.MaxLimit);
}

internal sealed class ListCategoriesPageHandler(IReadDb db) : IQueryHandler<ListCategoriesPageQuery, Result<Page<CategoryResponse>>>
{
    private sealed record Position(DateTimeOffset CreatedAt, Guid Id);

    public async ValueTask<Result<Page<CategoryResponse>>> Handle(ListCategoriesPageQuery query, CancellationToken cancellationToken)
    {
        if (!Paging.TryDecode<Position>(query.Cursor, out var after))
        {
            return Paging.InvalidCursor;
        }

        var rows = db.Categories.Where(c => c.IsSystem || c.HouseholdId == query.HouseholdId);
        if (after is not null)
        {
            rows = rows.Where(c => c.CreatedAt < after.CreatedAt || (c.CreatedAt == after.CreatedAt && c.Id.CompareTo(after.Id) < 0));
        }

        var items = await rows
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(query.Limit + 1)
            .Select(CategoryResponse.Projection)
            .ToListAsync(cancellationToken);

        var next = items.Count > query.Limit ? Paging.Encode(new Position(items[query.Limit - 1].CreatedAt, items[query.Limit - 1].Id)) : null;
        return new Page<CategoryResponse>(items.Take(query.Limit).ToList(), next);
    }
}

// ---- create -----------------------------------------------------------------

public sealed record CreateCategoryCommand(Guid HouseholdId, string Name, string ColorHex, string? Icon)
    : ICommand<Result<CategoryResponse>>, ICategoryFields;

internal sealed class CreateCategoryValidator : AbstractValidator<CreateCategoryCommand>
{
    public CreateCategoryValidator() => this.AddFieldRules();
}

internal sealed class CreateCategoryHandler(ICategoryRepository categories, IHouseholdAccess access, TimeProvider clock)
    : ICommandHandler<CreateCategoryCommand, Result<CategoryResponse>>
{
    public async ValueTask<Result<CategoryResponse>> Handle(CreateCategoryCommand command, CancellationToken cancellationToken)
    {
        var membership = await access.FindAsync(command.HouseholdId, cancellationToken);
        if (membership is null)
        {
            return HouseholdErrors.NotAMember;
        }

        if (!HouseholdPolicy.CanManageCategories(membership.Role, membership.Permissions))
        {
            return CategoryErrors.ManageNotAllowed;
        }

        var name = command.Name.Trim();
        if (await categories.NameExistsAsync(command.HouseholdId, name, null, cancellationToken))
        {
            return CategoryErrors.NameTaken;
        }

        var category = Category.CreateCustom(Guid.CreateVersion7(), command.HouseholdId, name, command.ColorHex, command.Icon, clock.GetUtcNow());
        categories.Add(category);
        return CategoryResponse.From(category);
    }
}

// ---- update -----------------------------------------------------------------

public sealed record UpdateCategoryCommand(Guid CategoryId, string Name, string ColorHex, string? Icon)
    : ICommand<Result<CategoryResponse>>, ICategoryFields;

internal sealed class UpdateCategoryValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryValidator() => this.AddFieldRules();
}

internal sealed class UpdateCategoryHandler(ICategoryRepository categories, IHouseholdAccess access)
    : ICommandHandler<UpdateCategoryCommand, Result<CategoryResponse>>
{
    public async ValueTask<Result<CategoryResponse>> Handle(UpdateCategoryCommand command, CancellationToken cancellationToken)
    {
        var found = await CategoryAccess.FindManageableAsync(categories, access, command.CategoryId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var category = found.Value;
        var name = command.Name.Trim();
        if (await categories.NameExistsAsync(category.HouseholdId!.Value, name, category.Id, cancellationToken))
        {
            return CategoryErrors.NameTaken;
        }

        var updated = category.Update(name, command.ColorHex, command.Icon);
        return updated.IsFailure ? updated.Error : CategoryResponse.From(category);
    }
}

// ---- delete -----------------------------------------------------------------

/// <summary>Transactions fall back to Uncategorized; a category a template still uses is refused.</summary>
public sealed record DeleteCategoryCommand(Guid CategoryId) : ICommand<Result>;

internal sealed class DeleteCategoryHandler(ICategoryRepository categories, IHouseholdAccess access)
    : ICommandHandler<DeleteCategoryCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteCategoryCommand command, CancellationToken cancellationToken)
    {
        var found = await CategoryAccess.FindManageableAsync(categories, access, command.CategoryId, cancellationToken);
        if (found.IsFailure)
        {
            return Result.Failure(found.Error);
        }

        if (await categories.IsUsedByRecurringAsync(found.Value.Id, cancellationToken))
        {
            return Result.Failure(CategoryErrors.InUseByRecurring);
        }

        categories.Remove(found.Value);
        return Result.Success();
    }
}

internal static class CategoryAccess
{
    /// <summary>
    /// Loads a category the caller may change. A system category is visible to everyone, so it answers
    /// <c>system-readonly</c>; another household's category is invisible (404).
    /// </summary>
    public static async Task<Result<Category>> FindManageableAsync(
        ICategoryRepository categories,
        IHouseholdAccess access,
        Guid categoryId,
        CancellationToken cancellationToken)
    {
        var category = await categories.GetAsync(categoryId, cancellationToken);
        if (category is null)
        {
            return CategoryErrors.NotFound;
        }

        if (category.IsSystem)
        {
            return CategoryErrors.SystemReadonly;
        }

        var membership = await access.FindAsync(category.HouseholdId!.Value, cancellationToken);
        if (membership is null)
        {
            return CategoryErrors.NotFound;
        }

        return HouseholdPolicy.CanManageCategories(membership.Role, membership.Permissions)
            ? category
            : CategoryErrors.ManageNotAllowed;
    }
}
