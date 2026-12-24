using System.Security.Claims;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Features.Expenses;
using ClearDesk.Api.Features.Leave;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Api.Features.Approvals;

public sealed record LeaveApprovalItem(
    Guid Id,
    string EmployeeName,
    string Department,
    LeaveType Type,
    DateOnly StartDate,
    DateOnly EndDate,
    bool HalfDay,
    decimal Days,
    string? Reason,
    DateTime CreatedAtUtc,
    double WaitingHours,
    decimal? AnnualDaysLeftAfter,
    IReadOnlyList<string> AlsoAway,
    bool Escalated,
    int Version);

public sealed record ExpenseApprovalItem(
    Guid Id,
    string EmployeeName,
    string Department,
    string Title,
    decimal Total,
    string Currency,
    ExpenseStatus Status,
    string Step,
    bool NeedsFinanceApproval,
    bool HasPolicyWarnings,
    int ItemCount,
    DateTime SubmittedAtUtc,
    double WaitingHours,
    bool Escalated,
    int Version);

public sealed record ApprovalQueue(IReadOnlyList<LeaveApprovalItem> Leave, IReadOnlyList<ExpenseApprovalItem> Expenses, IReadOnlyList<ExpenseApprovalItem> ToReimburse)
{
    public int Count => Leave.Count + Expenses.Count + ToReimburse.Count;
}

public static class ApprovalEndpoints
{
    /// <summary>After this long without a decision, HR sees the item too and can step in.</summary>
    public static readonly TimeSpan EscalateAfter = TimeSpan.FromHours(72);

    public static void MapApprovalEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/approvals").WithTags("Approvals").RequireAuthorization(Policies.Approver);

        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, IClock clock, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            return Results.Ok(await BuildQueueAsync(db, actor, clock.UtcNow, ct));
        })
        .Produces<ApprovalQueue>();

        group.MapPost("/leave/{id:guid}", async (Guid id, DecisionRequest req, ClaimsPrincipal user, AppDbContext db, LeaveService leave, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var r = await leave.DecideAsync(actor, id, req, ct);
            return Results.Ok(new { r.Id, r.Status, r.Version });
        })
        .Validate<DecisionRequest>();

        group.MapPost("/expenses/{id:guid}", async (Guid id, DecisionRequest req, ClaimsPrincipal user, AppDbContext db, ExpenseService expenses, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var c = await expenses.DecideAsync(actor, id, req, ct);
            return Results.Ok(new { c.Id, c.Status, c.Version });
        })
        .Validate<DecisionRequest>();
    }

    public static async Task<ApprovalQueue> BuildQueueAsync(AppDbContext db, Employee actor, DateTime now, CancellationToken ct)
    {
        var isAdmin = actor.Role == Role.Admin;
        var isFinance = actor.Role == Role.Finance;
        var escalateBefore = now - EscalateAfter;

        // ── Leave ──────────────────────────────────────────────────────────
        var pendingLeave = await db.LeaveRequests.AsNoTracking()
            .Include(r => r.Employee).ThenInclude(e => e!.Department)
            .Where(r => r.Status == LeaveStatus.Pending && r.EmployeeId != actor.Id)
            .Where(r => r.Employee!.ManagerId == actor.Id
                || (isAdmin && (r.Employee.ManagerId == null || r.CreatedAtUtc < escalateBefore)))
            .OrderBy(r => r.CreatedAtUtc)
            .ToListAsync(ct);

        var leaveItems = new List<LeaveApprovalItem>();
        if (pendingLeave.Count > 0)
        {
            var from = pendingLeave.Min(r => r.StartDate);
            var to = pendingLeave.Max(r => r.EndDate);
            var departments = pendingLeave.Select(r => r.Employee!.DepartmentId).Distinct().ToList();
            var requesterIds = pendingLeave.Select(r => r.EmployeeId).Distinct().ToList();

            var away = await db.LeaveRequests.AsNoTracking()
                .Where(r => r.Status == LeaveStatus.Approved && r.StartDate <= to && r.EndDate >= from
                    && departments.Contains(r.Employee!.DepartmentId))
                .Select(r => new { r.EmployeeId, r.Employee!.FullName, r.Employee.DepartmentId, r.StartDate, r.EndDate })
                .ToListAsync(ct);

            var years = pendingLeave.Select(r => r.StartDate.Year).Distinct().ToList();
            var annual = await db.LeaveRequests.AsNoTracking()
                .Where(r => requesterIds.Contains(r.EmployeeId) && r.Type == LeaveType.Annual && years.Contains(r.StartDate.Year))
                .ToListAsync(ct);

            foreach (var r in pendingLeave)
            {
                var e = r.Employee!;
                decimal? left = null;
                if (r.Type == LeaveType.Annual)
                {
                    var balance = LeaveBalanceCalculator.For(r.StartDate.Year, e.AnnualLeaveDays, annual.Where(a => a.EmployeeId == e.Id));
                    left = balance.Entitlement - balance.Approved - r.Days;
                }
                var alsoAway = away
                    .Where(a => a.DepartmentId == e.DepartmentId && a.EmployeeId != e.Id && a.StartDate <= r.EndDate && a.EndDate >= r.StartDate)
                    .Select(a => a.FullName)
                    .Distinct()
                    .OrderBy(n => n)
                    .ToList();

                leaveItems.Add(new LeaveApprovalItem(
                    r.Id, e.FullName, e.Department?.Name ?? "", r.Type, r.StartDate, r.EndDate, r.HalfDay, r.Days, r.Reason,
                    r.CreatedAtUtc, Hours(now - r.CreatedAtUtc), left, alsoAway,
                    e.ManagerId != actor.Id && e.ManagerId != null, r.Version));
            }
        }

        // ── Expenses ───────────────────────────────────────────────────────
        var claims = await db.ExpenseClaims.AsNoTracking()
            .Include(c => c.Employee).ThenInclude(e => e!.Department)
            .Where(c => c.EmployeeId != actor.Id)
            .Where(c =>
                (c.Status == ExpenseStatus.Submitted
                    && (c.Employee!.ManagerId == actor.Id || (isAdmin && (c.Employee.ManagerId == null || c.SubmittedAtUtc < escalateBefore))))
                || (c.Status == ExpenseStatus.AwaitingFinance
                    && c.ManagerApprovedById != actor.Id
                    && (isFinance || (isAdmin && c.ManagerApprovedAtUtc < escalateBefore)))
                || (c.Status == ExpenseStatus.Approved && isFinance))
            .OrderBy(c => c.SubmittedAtUtc)
            .Select(c => new { Claim = c, ItemCount = c.Items.Count })
            .ToListAsync(ct);

        ExpenseApprovalItem ToItem(ExpenseClaim c, int count)
        {
            var e = c.Employee!;
            var (step, since, escalated) = c.Status switch
            {
                ExpenseStatus.Submitted => ("Manager", c.SubmittedAtUtc, e.ManagerId != actor.Id && e.ManagerId != null),
                ExpenseStatus.AwaitingFinance => ("Finance", c.ManagerApprovedAtUtc ?? c.SubmittedAtUtc, !isFinance),
                _ => ("Payment", c.FinanceApprovedAtUtc ?? c.ManagerApprovedAtUtc ?? c.SubmittedAtUtc, false),
            };
            return new ExpenseApprovalItem(c.Id, e.FullName, e.Department?.Name ?? "", c.Title, c.Total, c.Currency, c.Status, step,
                c.NeedsFinanceApproval, c.HasPolicyWarnings, count, c.SubmittedAtUtc, Hours(now - since), escalated, c.Version);
        }

        var toDecide = claims.Where(x => x.Claim.Status != ExpenseStatus.Approved).Select(x => ToItem(x.Claim, x.ItemCount)).ToList();
        var toPay = claims.Where(x => x.Claim.Status == ExpenseStatus.Approved).Select(x => ToItem(x.Claim, x.ItemCount)).ToList();
        return new ApprovalQueue(leaveItems, toDecide, toPay);
    }

    private static double Hours(TimeSpan t) => Math.Round(Math.Max(0, t.TotalHours), 1);
}
