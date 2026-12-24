using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Leave;

namespace ClearDesk.Tests.Unit;

public class LeaveBalanceTests
{
    private static LeaveRequest R(LeaveType type, LeaveStatus status, decimal days, int year = 2027) => new()
    {
        Type = type,
        Status = status,
        Days = days,
        StartDate = new DateOnly(year, 3, 1),
        EndDate = new DateOnly(year, 3, 1),
    };

    [Fact]
    public void Approved_and_pending_annual_leave_reduce_what_is_available()
    {
        var balance = LeaveBalanceCalculator.For(2027, 25, [R(LeaveType.Annual, LeaveStatus.Approved, 5), R(LeaveType.Annual, LeaveStatus.Pending, 3)]);
        Assert.Equal(5, balance.Approved);
        Assert.Equal(3, balance.Pending);
        Assert.Equal(17, balance.Available);
    }

    [Fact]
    public void Sick_and_unpaid_leave_and_closed_requests_do_not_count()
    {
        var balance = LeaveBalanceCalculator.For(2027, 25,
        [
            R(LeaveType.Sick, LeaveStatus.Approved, 4),
            R(LeaveType.Unpaid, LeaveStatus.Approved, 2),
            R(LeaveType.Annual, LeaveStatus.Rejected, 5),
            R(LeaveType.Annual, LeaveStatus.Cancelled, 5),
        ]);
        Assert.Equal(25, balance.Available);
    }

    [Fact]
    public void Other_years_are_ignored()
    {
        var balance = LeaveBalanceCalculator.For(2027, 25, [R(LeaveType.Annual, LeaveStatus.Approved, 10, year: 2026)]);
        Assert.Equal(25, balance.Available);
    }
}
