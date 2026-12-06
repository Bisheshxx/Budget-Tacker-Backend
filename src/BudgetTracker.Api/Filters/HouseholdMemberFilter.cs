using BudgetTracker.Api.Http;
using BudgetTracker.Application.Abstractions.Authorization;
using BudgetTracker.Domain.Households;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BudgetTracker.Api.Filters;

/// <summary>
/// The central membership check for every route with a <c>{householdId}</c>: the caller must be an active member,
/// otherwise 403 <c>household.not-a-member</c> (also when the household does not exist). Registered globally, so
/// no household-routed action can forget it. Row-routed actions resolve the row's household in the handler
/// through the same <see cref="IHouseholdAccess"/>, answering 404 to non-members.
/// </summary>
public sealed class HouseholdMemberFilter(IHouseholdAccess access) : IAsyncActionFilter
{
    public const string RouteKey = "householdId";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.RouteData.Values.TryGetValue(RouteKey, out var raw))
        {
            var membership = Guid.TryParse(raw?.ToString(), out var householdId)
                ? await access.FindAsync(householdId, context.HttpContext.RequestAborted)
                : null;
            if (membership is null)
            {
                context.Result = HouseholdErrors.NotAMember.ToActionResult(context.HttpContext);
                return;
            }
        }

        await next();
    }
}
