using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.Profile.GetProfile;

public sealed record GetProfileQuery : IQuery<Result<UserProfileResponse>>;
