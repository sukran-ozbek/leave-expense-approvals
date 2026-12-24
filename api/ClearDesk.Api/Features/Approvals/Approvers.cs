using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Api.Features.Approvals;

public static class Approvers
{
    /// <summary>The direct manager, or the admins when someone has no (active) manager.</summary>
    public static async Task<List<Employee>> FirstStepAsync(AppDbContext db, Employee requester, CancellationToken ct)
    {
        if (requester.ManagerId is { } managerId)
        {
            var manager = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == managerId && e.IsActive, ct);
            if (manager is not null)
            {
                return [manager];
            }
        }

        return await db.Employees.AsNoTracking()
            .Where(e => e.Role == Role.Admin && e.IsActive && e.Id != requester.Id)
            .ToListAsync(ct);
    }

    /// <summary>Finance people who may give the second approval: not the claimant, not the first approver.</summary>
    public static Task<List<Employee>> FinanceStepAsync(AppDbContext db, ExpenseClaim claim, CancellationToken ct) =>
        db.Employees.AsNoTracking()
            .Where(e => e.Role == Role.Finance && e.IsActive && e.Id != claim.EmployeeId && e.Id != claim.ManagerApprovedById)
            .ToListAsync(ct);

    public static ApprovalEvent Event(SubjectKind subject, Guid subjectId, Employee actor, ApprovalAction action, string? note, DateTime at) => new()
    {
        Subject = subject,
        SubjectId = subjectId,
        ActorId = actor.Id,
        ActorName = actor.FullName,
        Action = action,
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        AtUtc = at,
    };
}
