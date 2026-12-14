using BudgetTracker.Api.Filters;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Categories;
using BudgetTracker.Application.Categories.CreateCategory;
using BudgetTracker.Application.Categories.DeleteCategory;
using BudgetTracker.Application.Categories.ListCategories;
using BudgetTracker.Application.Categories.ListCategoriesPage;
using BudgetTracker.Application.Categories.UpdateCategory;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Controllers;

/// <summary><c>ICategoryRepository</c>. Lists and creates are under the household; changes are addressed by category id.</summary>
[Route(ApiRoutes.V1)]
public sealed class CategoriesController(ISender sender) : ApiControllerBase(sender)
{
    public sealed record CategoryRequest(string Name, string ColorHex, string? Icon);

    [HttpGet("households/{householdId:guid}/categories")]
    [ProducesResponseType<IReadOnlyList<CategoryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid householdId, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListCategoriesQuery(householdId), ct));

    [HttpGet("households/{householdId:guid}/categories/page")]
    [ProducesResponseType<Page<CategoryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Page(Guid householdId, [FromQuery] int? limit, [FromQuery] string? cursor, CancellationToken ct) =>
        FromResult(await Sender.Send(new ListCategoriesPageQuery(householdId, limit ?? Paging.DefaultLimit, cursor), ct));

    [HttpPost("households/{householdId:guid}/categories")]
    [Idempotent]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid householdId, CategoryRequest request, CancellationToken ct) =>
        CreatedAt(
            await Sender.Send(new CreateCategoryCommand(householdId, request.Name, request.ColorHex, request.Icon), ct),
            c => $"categories/{c.Id}");

    [HttpPut("categories/{categoryId:guid}")]
    [ProducesResponseType<CategoryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid categoryId, CategoryRequest request, CancellationToken ct) =>
        FromResult(await Sender.Send(new UpdateCategoryCommand(categoryId, request.Name, request.ColorHex, request.Icon), ct));

    [HttpDelete("categories/{categoryId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid categoryId, CancellationToken ct) =>
        FromResult(await Sender.Send(new DeleteCategoryCommand(categoryId), ct));
}
