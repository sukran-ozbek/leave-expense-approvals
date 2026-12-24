using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Expenses;

namespace ClearDesk.Tests.Unit;

public class ExpensePolicyTests
{
    private static readonly CompanyOptions Options = new();

    [Fact]
    public void Items_over_the_category_limit_get_a_warning_but_are_allowed()
    {
        var result = ExpensePolicy.Evaluate([new(ExpenseCategory.Meals, 72.50m, true), new(ExpenseCategory.Meals, 60m, true)], Options);
        Assert.Equal("Over the meals limit of EUR 60 by EUR 12.50", result.Warnings[0]);
        Assert.Null(result.Warnings[1]); // exactly at the limit is fine
        Assert.True(result.HasWarnings);
        Assert.Equal(132.50m, result.Total);
    }

    [Fact]
    public void Categories_without_a_limit_never_warn()
    {
        var result = ExpensePolicy.Evaluate([new(ExpenseCategory.Travel, 2_000m, true)], Options);
        Assert.False(result.HasWarnings);
    }

    [Fact]
    public void Items_over_the_receipt_limit_need_a_receipt()
    {
        var result = ExpensePolicy.Evaluate(
            [new(ExpenseCategory.Travel, 25m, false), new(ExpenseCategory.Travel, 25.01m, false), new(ExpenseCategory.Travel, 90m, true)], Options);
        Assert.Equal([1], result.MissingReceipts);
    }

    [Theory]
    [InlineData(499.99, false)]
    [InlineData(500, true)]
    [InlineData(1200, true)]
    public void Finance_approves_large_claims_too(decimal amount, bool needsFinance)
    {
        var result = ExpensePolicy.Evaluate([new(ExpenseCategory.Travel, amount, true)], Options);
        Assert.Equal(needsFinance, result.NeedsFinanceApproval);
    }
}
