using System.Globalization;
using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Dashboard;

public sealed record LeaveRow(
    Guid Id, Guid EmployeeId, string Employee, string Department, LeaveType Type,
    DateOnly StartDate, DateOnly EndDate, decimal Days, LeaveStatus Status,
    DateTime CreatedAtUtc, DateTime? DecidedAtUtc, bool DecidedByPerson);

public sealed record ExpenseLine(ExpenseCategory Category, decimal Amount);

public sealed record ExpenseRow(
    Guid Id, Guid EmployeeId, string Employee, string Department, string Title, ExpenseStatus Status,
    decimal Total, bool HasPolicyWarnings, DateOnly SubmittedOn, DateTime SubmittedAtUtc,
    DateTime? FinalDecisionAtUtc, IReadOnlyList<ExpenseLine> Lines);

/// <summary>What's waiting right now, independent of the date filter.</summary>
public sealed record PendingSnapshot(int PendingApprovals, double? OldestPendingHours, decimal AwaitingPayment);

public sealed record KpiSet(
    int PendingApprovals,
    double? OldestPendingHours,
    double? AverageApprovalHours,
    double? MedianApprovalHours,
    decimal? ApprovalRate,
    decimal? LeaveDaysTaken,
    decimal? SickAbsenceRate,
    decimal? ExpenseSpend,
    int? ExpenseClaims,
    decimal? AverageClaim,
    decimal? OverPolicyRate,
    decimal? AwaitingPayment);

public sealed record MonthLeave(string Month, decimal Annual, decimal Sick, decimal Unpaid);

public sealed record NamedAmount(string Name, decimal Amount);

public sealed record MonthApprovalTime(string Month, double? LeaveHours, double? ExpenseHours);

public sealed record DashboardData(
    DateOnly From,
    DateOnly To,
    string Scope,
    bool IncludesLeave,
    bool IncludesExpenses,
    string Currency,
    int Headcount,
    KpiSet Kpis,
    IReadOnlyList<MonthLeave> LeaveByMonth,
    IReadOnlyList<NamedAmount> SpendByCategory,
    IReadOnlyList<NamedAmount> SpendByDepartment,
    IReadOnlyList<MonthApprovalTime> ApprovalTimeByMonth);

public sealed record DashboardInput(
    DateOnly From,
    DateOnly To,
    string Scope,
    bool IncludeLeave,
    bool IncludeExpenses,
    string Currency,
    int Headcount,
    int WorkingDaysInRange,
    IReadOnlyList<LeaveRow> Leave,
    IReadOnlyList<ExpenseRow> Expenses,
    PendingSnapshot Pending);

/// <summary>
/// Turns already-filtered rows into the dashboard. Pure, so every number on the screen has a test.
/// Leave counts by start date, expenses by submission date. Approval time is "submitted → last decision";
/// sick leave is left out of it because it's recorded automatically.
/// </summary>
public static class KpiCalculator
{
    public static DashboardData Calculate(DashboardInput input)
    {
        var months = Months(input.From, input.To);
        var leave = input.IncludeLeave ? input.Leave : [];
        var expenses = input.IncludeExpenses ? input.Expenses : [];

        // Approval times, in hours, for everything decided by a person.
        var leaveTimes = leave
            .Where(r => r.DecidedByPerson && r.DecidedAtUtc is not null && r.Status is LeaveStatus.Approved or LeaveStatus.Rejected)
            .Select(r => (Month: Month(r.StartDate), Hours: (r.DecidedAtUtc!.Value - r.CreatedAtUtc).TotalHours, Approved: r.Status == LeaveStatus.Approved))
            .ToList();
        var expenseTimes = expenses
            .Where(c => c.FinalDecisionAtUtc is not null && c.Status is ExpenseStatus.Approved or ExpenseStatus.Reimbursed or ExpenseStatus.Rejected)
            .Select(c => (Month: Month(c.SubmittedOn), Hours: (c.FinalDecisionAtUtc!.Value - c.SubmittedAtUtc).TotalHours, Approved: c.Status != ExpenseStatus.Rejected))
            .ToList();
        var allTimes = leaveTimes.Concat(expenseTimes).ToList();

        // Leave.
        var approvedLeave = leave.Where(r => r.Status == LeaveStatus.Approved).ToList();
        decimal? leaveDays = input.IncludeLeave ? approvedLeave.Sum(r => r.Days) : null;
        decimal? sickRate = null;
        if (input.IncludeLeave && input.Headcount > 0 && input.WorkingDaysInRange > 0)
        {
            var sick = approvedLeave.Where(r => r.Type == LeaveType.Sick).Sum(r => r.Days);
            sickRate = Math.Round(sick / (input.Headcount * (decimal)input.WorkingDaysInRange) * 100m, 1);
        }

        // Expenses.
        var counted = expenses.Where(c => c.Status is not ExpenseStatus.Cancelled).ToList();
        var spent = expenses.Where(c => c.Status is ExpenseStatus.Approved or ExpenseStatus.Reimbursed).ToList();
        decimal? spend = input.IncludeExpenses ? spent.Sum(c => c.Total) : null;
        decimal? averageClaim = input.IncludeExpenses && spent.Count > 0 ? Math.Round(spent.Sum(c => c.Total) / spent.Count, 2) : null;
        decimal? overPolicy = input.IncludeExpenses && counted.Count > 0
            ? Math.Round(counted.Count(c => c.HasPolicyWarnings) * 100m / counted.Count, 1)
            : null;

        var kpis = new KpiSet(
            input.Pending.PendingApprovals,
            input.Pending.OldestPendingHours is { } oldest ? Math.Round(oldest, 1) : null,
            allTimes.Count > 0 ? Math.Round(allTimes.Average(t => t.Hours), 1) : null,
            allTimes.Count > 0 ? Math.Round(Median(allTimes.Select(t => t.Hours)), 1) : null,
            allTimes.Count > 0 ? Math.Round(allTimes.Count(t => t.Approved) * 100m / allTimes.Count, 1) : null,
            leaveDays,
            sickRate,
            spend,
            input.IncludeExpenses ? counted.Count : null,
            averageClaim,
            overPolicy,
            input.IncludeExpenses ? input.Pending.AwaitingPayment : null);

        var leaveByMonth = input.IncludeLeave
            ? months.Select(m =>
            {
                var inMonth = approvedLeave.Where(r => Month(r.StartDate) == m).ToList();
                return new MonthLeave(m,
                    inMonth.Where(r => r.Type == LeaveType.Annual).Sum(r => r.Days),
                    inMonth.Where(r => r.Type == LeaveType.Sick).Sum(r => r.Days),
                    inMonth.Where(r => r.Type == LeaveType.Unpaid).Sum(r => r.Days));
            }).ToList()
            : [];

        var byCategory = spent
            .SelectMany(c => c.Lines)
            .GroupBy(l => l.Category)
            .Select(g => new NamedAmount(g.Key.ToString(), g.Sum(l => l.Amount)))
            .OrderByDescending(x => x.Amount)
            .ToList();

        var byDepartment = spent
            .GroupBy(c => c.Department)
            .Select(g => new NamedAmount(g.Key, g.Sum(c => c.Total)))
            .OrderByDescending(x => x.Amount)
            .ToList();

        var timeByMonth = months.Select(m => new MonthApprovalTime(
            m,
            AverageOrNull(leaveTimes.Where(t => t.Month == m).Select(t => t.Hours)),
            AverageOrNull(expenseTimes.Where(t => t.Month == m).Select(t => t.Hours)))).ToList();

        return new DashboardData(input.From, input.To, input.Scope, input.IncludeLeave, input.IncludeExpenses, input.Currency,
            input.Headcount, kpis, leaveByMonth, byCategory, byDepartment, timeByMonth);
    }

    internal static string Month(DateOnly d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>Every month the range touches, so a quiet month shows as zero instead of disappearing from the chart.</summary>
    internal static List<string> Months(DateOnly from, DateOnly to)
    {
        var list = new List<string>();
        for (var m = new DateOnly(from.Year, from.Month, 1); m <= to && list.Count < 36; m = m.AddMonths(1))
        {
            list.Add(Month(m));
        }
        return list;
    }

    internal static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0)
        {
            return 0;
        }
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static double? AverageOrNull(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 1);
    }
}
