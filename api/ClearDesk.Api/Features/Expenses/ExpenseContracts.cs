using ClearDesk.Api.Domain;
using FluentValidation;

namespace ClearDesk.Api.Features.Expenses;

public sealed record CreateExpenseItem(DateOnly Date, ExpenseCategory Category, decimal Amount, string Description, Guid? ReceiptId);

public sealed record CreateExpenseClaim(string Title, IReadOnlyList<CreateExpenseItem> Items);

public sealed record ExpenseItemDto(Guid Id, DateOnly Date, ExpenseCategory Category, decimal Amount, string Description, ReceiptDto? Receipt, string? PolicyWarning);

public sealed record ApprovalStepDto(ApprovalAction Action, string ActorName, string? Note, DateTime AtUtc);

public sealed record ExpenseClaimDto(
    Guid Id,
    Guid EmployeeId,
    string Title,
    string EmployeeName,
    ExpenseStatus Status,
    decimal Total,
    string Currency,
    bool NeedsFinanceApproval,
    bool HasPolicyWarnings,
    DateTime SubmittedAtUtc,
    string? DecisionNote,
    IReadOnlyList<ExpenseItemDto> Items,
    IReadOnlyList<ApprovalStepDto> History,
    bool CanCancel,
    int Version);

public sealed record ExpenseSummaryDto(Guid Id, string Title, ExpenseStatus Status, decimal Total, string Currency, int ItemCount, bool HasPolicyWarnings, DateTime SubmittedAtUtc);

public sealed class CreateExpenseClaimValidator : AbstractValidator<CreateExpenseClaim>
{
    public CreateExpenseClaimValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Items).NotEmpty().WithMessage("Add at least one item.");
        RuleFor(x => x.Items.Count).LessThanOrEqualTo(30).WithMessage("A claim can have up to 30 items. Please split it.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.Category).IsInEnum();
            item.RuleFor(i => i.Amount).GreaterThan(0).LessThanOrEqualTo(10_000)
                .WithMessage("Each amount must be more than 0 and at most 10,000.");
            item.RuleFor(i => i.Amount).Must(a => decimal.Round(a, 2) == a).WithMessage("Use at most two decimals.");
            item.RuleFor(i => i.Description).NotEmpty().MaximumLength(200);
        });
    }
}

public sealed record ReimburseRequest(int Version);
