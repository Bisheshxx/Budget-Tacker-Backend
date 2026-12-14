namespace BudgetTracker.Domain.Profiles;

public interface IUserProfileRepository
{
    Task<UserProfile?> GetAsync(Guid id, CancellationToken cancellationToken);

    void Add(UserProfile profile);
}
