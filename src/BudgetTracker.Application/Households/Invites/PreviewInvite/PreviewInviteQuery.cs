using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Households.Invites.PreviewInvite;

/// <summary>What the join screen shows before the user commits. The token travels in a body, never a URL.</summary>
public sealed record PreviewInviteQuery(string Token) : IQuery<Result<InvitePreviewResponse>>;
