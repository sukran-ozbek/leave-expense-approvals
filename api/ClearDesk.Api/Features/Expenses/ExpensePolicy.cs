using System.Globalization;
using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Expenses;

public sealed record PolicyItemInput(ExpenseCategory Category, decimal Amount, bool HasReceipt);

public sealed record PolicyResult(decimal Total, bool NeedsFinanceApproval, IReadOnlyList<string?> Warnings, IReadOnlyList<int> MissingReceipts)
{
    public bool HasWarnings => Warnings.Any(w => w is not null);
}

/// <summary>
/// The company's expense rules, in one pure function: totals, which items need a receipt,
/// which go over a category limit (a warning for the approver, not a block), and whether finance must approve too.
/// </summary>
public static class ExpensePolicy
{
    public static PolicyResult Evaluate(IReadOnlyList<PolicyItemInput> items, CompanyOptions options)
    {
        var warnings = new List<string?>(items.Count);
        var missing = new List<int>();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Amount > options.ReceiptRequiredAbove && !item.HasReceipt)
            {
                missing.Add(i);
            }

            warnings.Add(options.CategoryLimits.TryGetValue(item.Category.ToString(), out var limit) && item.Amount > limit
                ? $"Over the {item.Category.ToString().ToLowerInvariant()} limit of {options.Currency} {limit.ToString("N0", CultureInfo.InvariantCulture)} by {options.Currency} {(item.Amount - limit).ToString("N2", CultureInfo.InvariantCulture)}"
                : null);
        }

        var total = items.Sum(i => i.Amount);
        return new PolicyResult(total, total >= options.FinanceApprovalThreshold, warnings, missing);
    }
}
