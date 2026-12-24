using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Dashboard;

namespace ClearDesk.Tests.Unit;

public class KpiCalculatorTests
{
    private static readonly DateTime T0 = new(2026, 10, 5, 9, 0, 0, DateTimeKind.Utc);

    private static LeaveRow Leave(LeaveType type, int month, decimal days, LeaveStatus status = LeaveStatus.Approved, double? decidedAfterHours = 10, bool byPerson = true) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "A", "Sales", type, new DateOnly(2026, month, 5), new DateOnly(2026, month, 5), days, status,
            T0, decidedAfterHours is { } h ? T0.AddHours(h) : null, byPerson);

    private static ExpenseRow Expense(ExpenseStatus status, decimal total, string dept = "Sales", bool warning = false, double? decidedAfterHours = 20, int month = 10) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "A", dept, "Trip", status, total, warning, new DateOnly(2026, month, 6), T0,
            decidedAfterHours is { } h ? T0.AddHours(h) : null, [new(ExpenseCategory.Travel, total)]);

    private static DashboardInput Input(IReadOnlyList<LeaveRow> leave, IReadOnlyList<ExpenseRow> expenses, bool includeLeave = true, int headcount = 10, int workingDays = 20) =>
        new(new DateOnly(2026, 9, 1), new DateOnly(2026, 11, 30), "Company", includeLeave, true, "EUR", headcount, workingDays, leave, expenses,
            new PendingSnapshot(3, 50, 120m));

    [Fact]
    public void Every_month_in_range_appears_even_when_empty()
    {
        var d = KpiCalculator.Calculate(Input([Leave(LeaveType.Annual, 10, 3)], []));
        Assert.Equal(["2026-09", "2026-10", "2026-11"], d.LeaveByMonth.Select(m => m.Month));
        Assert.Equal(0, d.LeaveByMonth[0].Annual);
        Assert.Equal(3, d.LeaveByMonth[1].Annual);
    }

    [Fact]
    public void Leave_days_count_only_approved_leave()
    {
        var d = KpiCalculator.Calculate(Input(
            [Leave(LeaveType.Annual, 10, 3), Leave(LeaveType.Annual, 10, 4, LeaveStatus.Pending, null), Leave(LeaveType.Annual, 10, 2, LeaveStatus.Rejected)],
            []));
        Assert.Equal(3, d.Kpis.LeaveDaysTaken);
    }

    [Fact]
    public void Sick_absence_rate_is_sick_days_over_available_days()
    {
        // 10 people x 20 working days = 200 days; 5 sick days = 2.5 %.
        var d = KpiCalculator.Calculate(Input([Leave(LeaveType.Sick, 10, 3, byPerson: false), Leave(LeaveType.Sick, 11, 2, byPerson: false)], []));
        Assert.Equal(2.5m, d.Kpis.SickAbsenceRate);
    }

    [Fact]
    public void Approval_time_leaves_out_automatic_sick_leave_and_open_requests()
    {
        var d = KpiCalculator.Calculate(Input(
            [Leave(LeaveType.Annual, 10, 1, decidedAfterHours: 2), Leave(LeaveType.Sick, 10, 1, decidedAfterHours: 0, byPerson: false), Leave(LeaveType.Annual, 10, 1, LeaveStatus.Pending, null)],
            [Expense(ExpenseStatus.Approved, 100, decidedAfterHours: 10), Expense(ExpenseStatus.Rejected, 50, decidedAfterHours: 30)]));
        Assert.Equal(14, d.Kpis.AverageApprovalHours); // (2 + 10 + 30) / 3
        Assert.Equal(10, d.Kpis.MedianApprovalHours);
        Assert.Equal(66.7m, d.Kpis.ApprovalRate);
    }

    [Fact]
    public void Spend_counts_approved_and_paid_claims_only()
    {
        var d = KpiCalculator.Calculate(Input([],
        [
            Expense(ExpenseStatus.Approved, 100),
            Expense(ExpenseStatus.Reimbursed, 300, dept: "Engineering"),
            Expense(ExpenseStatus.Submitted, 999, decidedAfterHours: null),
            Expense(ExpenseStatus.Rejected, 50),
            Expense(ExpenseStatus.Cancelled, 70, decidedAfterHours: null),
        ]));
        Assert.Equal(400, d.Kpis.ExpenseSpend);
        Assert.Equal(200, d.Kpis.AverageClaim);
        Assert.Equal(4, d.Kpis.ExpenseClaims); // cancelled ones are not counted
        Assert.Equal([new NamedAmount("Engineering", 300), new NamedAmount("Sales", 100)], d.SpendByDepartment);
        Assert.Equal(400, d.SpendByCategory.Single().Amount);
    }

    [Fact]
    public void Over_policy_rate_is_per_claim()
    {
        var d = KpiCalculator.Calculate(Input([], [Expense(ExpenseStatus.Approved, 100, warning: true), Expense(ExpenseStatus.Approved, 100), Expense(ExpenseStatus.Submitted, 100, decidedAfterHours: null), Expense(ExpenseStatus.Approved, 100)]));
        Assert.Equal(25m, d.Kpis.OverPolicyRate);
    }

    [Fact]
    public void Finance_scope_hides_leave()
    {
        var d = KpiCalculator.Calculate(Input([Leave(LeaveType.Sick, 10, 3)], [Expense(ExpenseStatus.Approved, 100)], includeLeave: false));
        Assert.Null(d.Kpis.LeaveDaysTaken);
        Assert.Null(d.Kpis.SickAbsenceRate);
        Assert.Empty(d.LeaveByMonth);
        Assert.Equal(100, d.Kpis.ExpenseSpend);
        Assert.Null(d.ApprovalTimeByMonth[1].LeaveHours);
    }

    [Fact]
    public void No_data_gives_nulls_not_zeros_for_averages()
    {
        var d = KpiCalculator.Calculate(Input([], []));
        Assert.Null(d.Kpis.AverageApprovalHours);
        Assert.Null(d.Kpis.AverageClaim);
        Assert.Null(d.Kpis.OverPolicyRate);
        Assert.Equal(3, d.Kpis.PendingApprovals);
    }

    [Fact]
    public void Median_of_even_count_is_the_middle_pair_average()
    {
        Assert.Equal(2.5, KpiCalculator.Median([4, 1, 3, 2]));
    }
}
