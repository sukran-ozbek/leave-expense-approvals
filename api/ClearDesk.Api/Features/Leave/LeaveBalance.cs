using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Leave;

/// <param name="Approved">Approved annual leave in the year, taken or still ahead.</param>
/// <param name="Pending">Requested, waiting for a decision. Counted against what can still be requested.</param>
/// <param name="Available">What a new request can use: entitlement − approved − pending.</param>
public sealed record LeaveBalance(int Year, decimal Entitlement, decimal Approved, decimal Pending, decimal Available);

public static class LeaveBalanceCalculator
{
    /// <summary>Only annual leave uses the allowance. Sick and unpaid leave are tracked but don't reduce it.</summary>
    public static LeaveBalance For(int year, decimal entitlement, IEnumerable<LeaveRequest> requests)
    {
        var annual = requests.Where(r => r.Type == LeaveType.Annual && r.StartDate.Year == year).ToList();
        var approved = annual.Where(r => r.Status == LeaveStatus.Approved).Sum(r => r.Days);
        var pending = annual.Where(r => r.Status == LeaveStatus.Pending).Sum(r => r.Days);
        return new LeaveBalance(year, entitlement, approved, pending, entitlement - approved - pending);
    }
}
