using BudgetTracker.Domain.Transactions;
using Xunit;

namespace BudgetTracker.UnitTests.Domain;

public class TransactionTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.NewGuid();

    private static Transaction New(int amount = 500) =>
        Transaction.Record(Guid.NewGuid(), Guid.NewGuid(), Author, null, TransactionType.Expense, amount, "  lunch ", new DateOnly(2026, 6, 1), Now).Value;

    [Fact]
    public void Record_stamps_author_version_and_trims_the_note()
    {
        var tx = New();
        Assert.Equal(Author, tx.CreatedBy);
        Assert.Equal(1, tx.Version);
        Assert.Equal("lunch", tx.Note);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Amount_must_be_positive(int amount)
    {
        var result = Transaction.Record(Guid.NewGuid(), Guid.NewGuid(), Author, null, TransactionType.Expense, amount, null, new DateOnly(2026, 6, 1), Now);
        Assert.Equal("validation.failed", result.Error?.Code);
    }

    [Fact]
    public void Update_increments_version_and_stamps_the_editor()
    {
        var tx = New();
        var editor = Guid.NewGuid();

        var result = tx.Update(editor, 1, null, TransactionType.Income, 900, null, new DateOnly(2026, 6, 2), null, Now.AddHours(1));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, tx.Version);
        Assert.Equal(editor, tx.UpdatedBy);
        Assert.Equal(Now.AddHours(1), tx.UpdatedAt);
        Assert.Equal(Author, tx.CreatedBy);
    }

    [Fact]
    public void Update_with_a_stale_version_is_a_conflict()
    {
        var tx = New();
        var result = tx.Update(Author, 7, null, TransactionType.Expense, 900, null, new DateOnly(2026, 6, 2), null, Now);
        Assert.Equal("transaction.stale-version", result.Error?.Code);
        Assert.Equal(1, tx.Version);
    }
}
