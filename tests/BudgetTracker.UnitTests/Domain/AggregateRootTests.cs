using BudgetTracker.Domain.SharedKernel;
using Xunit;

namespace BudgetTracker.UnitTests.Domain;

public class AggregateRootTests
{
    private sealed record Happened : IDomainEvent;

    private sealed class Thing(Guid id) : AggregateRoot<Guid>(id)
    {
        public void Do() => Raise(new Happened());
    }

    private sealed class OtherThing(Guid id) : Entity<Guid>(id);

    [Fact]
    public void Entities_with_the_same_type_and_id_are_equal()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new Thing(id), new Thing(id));
        Assert.NotEqual(new Thing(id), new Thing(Guid.NewGuid()));
    }

    [Fact]
    public void Entities_of_different_types_are_not_equal_even_with_the_same_id()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual<object>(new Thing(id), new OtherThing(id));
    }

    [Fact]
    public void Aggregates_record_domain_events_until_cleared()
    {
        var thing = new Thing(Guid.NewGuid());

        thing.Do();
        Assert.IsType<Happened>(Assert.Single(thing.DomainEvents));

        thing.ClearDomainEvents();
        Assert.Empty(thing.DomainEvents);
    }
}
