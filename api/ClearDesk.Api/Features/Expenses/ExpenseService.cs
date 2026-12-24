using System.Globalization;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Leave;
using ClearDesk.Api.Infrastructure;
using ClearDesk.Api.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Features.Expenses;

public sealed class ExpenseService(AppDbContext db, IClock clock, Notifier notifier, IOptions<CompanyOptions> company)
{
    /// <summary>Older items usually mean a lost receipt or a forgotten trip; finance handles those by hand.</summary>
    public const int MaxAgeDays = 90;

    private CompanyOptions C => company.Value;

    public async Task<ExpenseClaim> CreateAsync(Employee actor, CreateExpenseClaim req, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var today = C.Today(now);

        for (var i = 0; i < req.Items.Count; i++)
        {
            var item = req.Items[i];
            if (item.Date > today)
            {
                throw AppException.BadRequest("future_date", $"Item {i + 1}: the date is in the future.");
            }
            if (item.Date < today.AddDays(-MaxAgeDays))
            {
                throw AppException.BadRequest("too_old", $"Item {i + 1}: expenses older than {MaxAgeDays} days go to finance directly.");
            }
        }

        // Receipts must be the claimant's own uploads and not already used on another claim.
        var receiptIds = req.Items.Where(i => i.ReceiptId is not null).Select(i => i.ReceiptId!.Value).ToList();
        if (receiptIds.Distinct().Count() != receiptIds.Count)
        {
            throw AppException.BadRequest("receipt_reused", "Each receipt can be attached to one item only.");
        }
        if (receiptIds.Count > 0)
        {
            var own = await db.Receipts.AsNoTracking()
                .Where(r => receiptIds.Contains(r.Id) && r.UploadedById == actor.Id)
                .Select(r => r.Id)
                .ToListAsync(ct);
            if (own.Count != receiptIds.Count)
            {
                throw AppException.BadRequest("receipt_not_found", "One of the receipts wasn't found. Please upload it again.");
            }
            var used = await db.ExpenseItems.AsNoTracking()
                .Where(i => i.ReceiptId != null && receiptIds.Contains(i.ReceiptId.Value))
                .Join(db.ExpenseClaims, i => i.ClaimId, c => c.Id, (i, c) => c.Status)
                .AnyAsync(s => s != ExpenseStatus.Cancelled && s != ExpenseStatus.Rejected, ct);
            if (used)
            {
                throw AppException.Conflict("receipt_reused", "One of these receipts is already on another claim.");
            }
        }

        var policy = ExpensePolicy.Evaluate(
            req.Items.Select(i => new PolicyItemInput(i.Category, i.Amount, i.ReceiptId is not null)).ToList(), C);
        if (policy.MissingReceipts.Count > 0)
        {
            var list = string.Join(", ", policy.MissingReceipts.Select(i => (i + 1).ToString(CultureInfo.InvariantCulture)));
            throw AppException.BadRequest("receipt_required",
                $"Items over {C.Currency} {C.ReceiptRequiredAbove:0} need a receipt (item {list}).");
        }

        var claim = new ExpenseClaim
        {
            EmployeeId = actor.Id,
            Title = req.Title.Trim(),
            Currency = C.Currency,
            Total = policy.Total,
            NeedsFinanceApproval = policy.NeedsFinanceApproval,
            HasPolicyWarnings = policy.HasWarnings,
            SubmittedAtUtc = now,
            Items = req.Items.Select((i, idx) => new ExpenseItem
            {
                Date = i.Date,
                Category = i.Category,
                Amount = i.Amount,
                Description = i.Description.Trim(),
                ReceiptId = i.ReceiptId,
                PolicyWarning = policy.Warnings[idx],
            }).ToList(),
        };
        db.ExpenseClaims.Add(claim);
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, actor, ApprovalAction.Submitted, null, now));
        notifier.ExpenseSubmitted(claim, actor, await Approvers.FirstStepAsync(db, actor, ct));

        await db.SaveChangesAsync(ct);
        return claim;
    }

    public async Task<ExpenseClaim> DecideAsync(Employee actor, Guid id, DecisionRequest req, CancellationToken ct)
    {
        var claim = await Load(id, ct);
        var claimant = claim.Employee!;

        if (claim.Status is not (ExpenseStatus.Submitted or ExpenseStatus.AwaitingFinance))
        {
            throw AppException.Conflict("already_decided", $"This claim is already {Describe(claim.Status)}.");
        }
        if (!ApprovalRules.CanDecideExpense(actor, claimant, claim))
        {
            throw AppException.Forbidden(
                actor.Id == claimant.Id ? "You can't approve your own claim."
                : claim.Status == ExpenseStatus.AwaitingFinance && actor.Id == claim.ManagerApprovedById
                    ? "You gave the first approval, so someone else in finance gives the second."
                : claim.Status == ExpenseStatus.AwaitingFinance ? "This claim is waiting for finance."
                : "Only this person's manager or HR can decide this claim.");
        }
        if (claim.Version != req.Version)
        {
            throw AppException.Conflict("changed", "Someone else changed this claim a moment ago. Refresh to see the latest version.");
        }

        var now = clock.UtcNow;
        var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        ApprovalAction action;

        if (req.Decision == Decision.Reject)
        {
            claim.Status = ExpenseStatus.Rejected;
            claim.RejectedById = actor.Id;
            claim.RejectedAtUtc = now;
            action = ApprovalAction.Rejected;
        }
        else if (claim.Status == ExpenseStatus.Submitted)
        {
            claim.ManagerApprovedById = actor.Id;
            claim.ManagerApprovedAtUtc = now;
            claim.Status = claim.NeedsFinanceApproval ? ExpenseStatus.AwaitingFinance : ExpenseStatus.Approved;
            action = ApprovalAction.Approved;
        }
        else
        {
            claim.FinanceApprovedById = actor.Id;
            claim.FinanceApprovedAtUtc = now;
            claim.Status = ExpenseStatus.Approved;
            action = ApprovalAction.FinanceApproved;
        }

        claim.DecisionNote = note ?? claim.DecisionNote;
        claim.Version++;
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, actor, action, note, now));
        notifier.ExpenseDecided(claim, claimant, actor);
        if (claim.Status == ExpenseStatus.AwaitingFinance)
        {
            notifier.ExpenseNeedsFinance(claim, claimant, await Approvers.FinanceStepAsync(db, claim, ct));
        }

        await SaveOrConflictAsync(ct);
        return claim;
    }

    public async Task<ExpenseClaim> ReimburseAsync(Employee actor, Guid id, int version, CancellationToken ct)
    {
        var claim = await Load(id, ct);
        if (claim.Status != ExpenseStatus.Approved)
        {
            throw AppException.Conflict("not_approved", $"Only approved claims can be paid; this one is {Describe(claim.Status)}.");
        }
        if (!ApprovalRules.CanReimburse(actor, claim))
        {
            throw AppException.Forbidden(actor.Id == claim.EmployeeId ? "You can't mark your own claim as paid." : "Only finance can mark claims as paid.");
        }
        if (claim.Version != version)
        {
            throw AppException.Conflict("changed", "Someone else changed this claim a moment ago. Refresh to see the latest version.");
        }

        var now = clock.UtcNow;
        claim.Status = ExpenseStatus.Reimbursed;
        claim.ReimbursedAtUtc = now;
        claim.ReimbursedById = actor.Id;
        claim.Version++;
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, actor, ApprovalAction.Reimbursed, null, now));
        notifier.ExpenseReimbursed(claim, claim.Employee!);
        await SaveOrConflictAsync(ct);
        return claim;
    }

    public async Task<ExpenseClaim> CancelAsync(Employee actor, Guid id, CancellationToken ct)
    {
        var claim = await Load(id, ct);
        if (claim.EmployeeId != actor.Id)
        {
            throw AppException.NotFound("The claim");
        }
        if (!CanCancel(claim))
        {
            throw AppException.Conflict("cannot_cancel", $"This claim is already {Describe(claim.Status)}, so it can't be withdrawn.");
        }
        claim.Status = ExpenseStatus.Cancelled;
        claim.Version++;
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, actor, ApprovalAction.Cancelled, null, clock.UtcNow));
        await SaveOrConflictAsync(ct);
        return claim;
    }

    public static bool CanCancel(ExpenseClaim c) => c.Status is ExpenseStatus.Submitted or ExpenseStatus.AwaitingFinance;

    public async Task<ExpenseClaimDto> ToDtoAsync(ExpenseClaim c, CancellationToken ct)
    {
        var history = await db.ApprovalEvents.AsNoTracking()
            .Where(e => e.Subject == SubjectKind.Expense && e.SubjectId == c.Id)
            .OrderBy(e => e.AtUtc)
            .Select(e => new ApprovalStepDto(e.Action, e.ActorName, e.Note, e.AtUtc))
            .ToListAsync(ct);

        return new ExpenseClaimDto(
            c.Id, c.EmployeeId, c.Title, c.Employee?.FullName ?? "", c.Status, c.Total, c.Currency, c.NeedsFinanceApproval, c.HasPolicyWarnings,
            c.SubmittedAtUtc, c.DecisionNote,
            c.Items.OrderBy(i => i.Date).Select(i => new ExpenseItemDto(i.Id, i.Date, i.Category, i.Amount, i.Description,
                i.Receipt is null ? null : new ReceiptDto(i.Receipt.Id, i.Receipt.FileName, i.Receipt.ContentType, i.Receipt.SizeBytes),
                i.PolicyWarning)).ToList(),
            history, CanCancel(c), c.Version);
    }

    public Task<ExpenseClaim?> FindAsync(Guid id, CancellationToken ct) =>
        db.ExpenseClaims
            .Include(c => c.Employee)
            .Include(c => c.Items).ThenInclude(i => i.Receipt)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    private async Task<ExpenseClaim> Load(Guid id, CancellationToken ct) =>
        await FindAsync(id, ct) ?? throw AppException.NotFound("The claim");

    internal static string Describe(ExpenseStatus s) => s switch
    {
        ExpenseStatus.Submitted => "waiting for the manager",
        ExpenseStatus.AwaitingFinance => "waiting for finance",
        ExpenseStatus.Approved => "approved",
        ExpenseStatus.Reimbursed => "paid",
        ExpenseStatus.Rejected => "declined",
        _ => "withdrawn",
    };

    private async Task SaveOrConflictAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("changed", "Someone else changed this claim a moment ago. Refresh to see the latest version.");
        }
    }
}
