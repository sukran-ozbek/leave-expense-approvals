using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Infrastructure;
using ClearDesk.Api.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Features.Leave;

public sealed class LeaveService(AppDbContext db, IClock clock, Notifier notifier, IOptions<CompanyOptions> company)
{
    /// <summary>Sick leave is often recorded after the fact.</summary>
    public const int SickLeaveDaysBack = 14;

    public async Task<IReadOnlySet<DateOnly>> HolidaysAsync(DateOnly from, DateOnly to, CancellationToken ct) =>
        (await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Date >= from && h.Date <= to)
            .Select(h => h.Date)
            .ToListAsync(ct)).ToHashSet();

    public async Task<LeaveBalance> BalanceAsync(Employee employee, int year, CancellationToken ct)
    {
        var requests = await db.LeaveRequests.AsNoTracking()
            .Where(r => r.EmployeeId == employee.Id && r.Type == LeaveType.Annual && r.StartDate.Year == year)
            .ToListAsync(ct);
        return LeaveBalanceCalculator.For(year, employee.AnnualLeaveDays, requests);
    }

    public async Task<LeavePreview> PreviewAsync(Employee employee, DateOnly start, DateOnly end, bool halfDay, CancellationToken ct)
    {
        if (end < start)
        {
            throw AppException.BadRequest("invalid_range", "The end date can't be before the start date.");
        }
        var holidays = await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Date >= start && h.Date <= end)
            .ToListAsync(ct);
        var days = WorkingDays.Count(start, end, halfDay && start == end, holidays.Select(h => h.Date).ToHashSet());
        var names = holidays
            .Where(h => h.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .OrderBy(h => h.Date)
            .Select(h => $"{h.Name} ({h.Date:d MMM})")
            .ToList();
        return new LeavePreview(days, names, await BalanceAsync(employee, start.Year, ct));
    }

    public async Task<LeaveRequest> CreateAsync(Employee actor, CreateLeaveRequest req, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var today = company.Value.Today(now);

        if (req.Type == LeaveType.Sick)
        {
            if (req.StartDate < today.AddDays(-SickLeaveDaysBack))
            {
                throw AppException.BadRequest("too_far_back", $"Sick leave can be recorded up to {SickLeaveDaysBack} days back. For older dates, please contact HR.");
            }
        }
        else if (req.StartDate < today)
        {
            throw AppException.BadRequest("in_the_past", "Annual and unpaid leave must start today or later.");
        }

        if (req.StartDate > today.AddMonths(company.Value.MaxMonthsAhead))
        {
            throw AppException.BadRequest("too_far_ahead", $"Leave can be requested up to {company.Value.MaxMonthsAhead} months ahead.");
        }

        var holidays = await HolidaysAsync(req.StartDate, req.EndDate, ct);
        var days = WorkingDays.Count(req.StartDate, req.EndDate, req.HalfDay, holidays);
        if (days == 0)
        {
            throw AppException.BadRequest("no_working_days", "Those dates are all weekends or public holidays, so there's nothing to request.");
        }

        var overlapping = await db.LeaveRequests.AsNoTracking()
            .Where(r => r.EmployeeId == actor.Id
                && (r.Status == LeaveStatus.Pending || r.Status == LeaveStatus.Approved)
                && r.StartDate <= req.EndDate && r.EndDate >= req.StartDate)
            .OrderBy(r => r.StartDate)
            .FirstOrDefaultAsync(ct);
        if (overlapping is not null)
        {
            throw AppException.Conflict("overlap",
                $"You already have {Notifier.Label(overlapping.Type)} ({overlapping.Status.ToString().ToLowerInvariant()}) on {Notifier.Period(overlapping)}. Cancel it first or pick other dates.");
        }

        if (req.Type == LeaveType.Annual)
        {
            var balance = await BalanceAsync(actor, req.StartDate.Year, ct);
            if (days > balance.Available)
            {
                throw AppException.BadRequest("not_enough_days",
                    $"This needs {Notifier.Days(days)}, but you have {Notifier.Days(Math.Max(0, balance.Available))} of annual leave left for {balance.Year} (pending requests included).");
            }
        }

        var request = new LeaveRequest
        {
            EmployeeId = actor.Id,
            Type = req.Type,
            StartDate = req.StartDate,
            EndDate = req.EndDate,
            HalfDay = req.HalfDay,
            Days = days,
            Reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim(),
            CreatedAtUtc = now,
        };
        db.LeaveRequests.Add(request);
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Leave, request.Id, actor, ApprovalAction.Submitted, request.Reason, now));

        var approvers = await Approvers.FirstStepAsync(db, actor, ct);
        if (req.Type == LeaveType.Sick)
        {
            // Sick leave is recorded, not approved: the manager is told, nobody has to click anything.
            request.Status = LeaveStatus.Approved;
            request.DecidedAtUtc = now;
            request.DecisionNote = "Recorded automatically: sick leave doesn't need an approval.";
            notifier.SickLeaveRecorded(request, actor, approvers);
        }
        else
        {
            notifier.LeaveSubmitted(request, actor, approvers);
        }

        await db.SaveChangesAsync(ct);
        return request;
    }

    public async Task<LeaveRequest> DecideAsync(Employee actor, Guid id, DecisionRequest req, CancellationToken ct)
    {
        var request = await db.LeaveRequests.Include(r => r.Employee).FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw AppException.NotFound("The leave request");
        var requester = request.Employee!;

        if (!ApprovalRules.CanDecideLeave(actor, requester))
        {
            throw actor.Id == requester.Id
                ? AppException.Forbidden("You can't approve your own request.")
                : AppException.Forbidden("Only this person's manager or HR can decide this request.");
        }
        if (request.Status != LeaveStatus.Pending)
        {
            throw AppException.Conflict("already_decided", $"This request is already {request.Status.ToString().ToLowerInvariant()}.");
        }
        if (request.Version != req.Version)
        {
            throw AppException.Conflict("changed", "Someone else changed this request a moment ago. Refresh to see the latest version.");
        }

        var now = clock.UtcNow;
        request.Status = req.Decision == Decision.Approve ? LeaveStatus.Approved : LeaveStatus.Rejected;
        request.DecidedById = actor.Id;
        request.DecidedAtUtc = now;
        request.DecisionNote = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        request.Version++;

        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Leave, request.Id, actor,
            req.Decision == Decision.Approve ? ApprovalAction.Approved : ApprovalAction.Rejected, req.Note, now));
        notifier.LeaveDecided(request, requester, actor);

        await SaveOrConflictAsync(ct);
        return request;
    }

    public async Task<LeaveRequest> CancelAsync(Employee actor, Guid id, CancellationToken ct)
    {
        var request = await db.LeaveRequests.FirstOrDefaultAsync(r => r.Id == id && r.EmployeeId == actor.Id, ct)
            ?? throw AppException.NotFound("The leave request");

        var today = company.Value.Today(clock.UtcNow);
        if (!CanCancel(request, today))
        {
            throw AppException.Conflict("cannot_cancel", request.Status is LeaveStatus.Pending or LeaveStatus.Approved
                ? "This leave has already started. Please ask your manager or HR to change it."
                : $"This request is already {request.Status.ToString().ToLowerInvariant()}.");
        }

        var wasApproved = request.Status == LeaveStatus.Approved;
        var now = clock.UtcNow;
        request.Status = LeaveStatus.Cancelled;
        request.Version++;
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Leave, request.Id, actor, ApprovalAction.Cancelled, null, now));
        if (wasApproved || request.Type != LeaveType.Sick)
        {
            notifier.LeaveCancelled(request, actor, await Approvers.FirstStepAsync(db, actor, ct));
        }

        await SaveOrConflictAsync(ct);
        return request;
    }

    /// <summary>Pending requests, and approved ones that haven't started, can be cancelled by the requester.</summary>
    public static bool CanCancel(LeaveRequest r, DateOnly today) =>
        r.Status == LeaveStatus.Pending || (r.Status == LeaveStatus.Approved && r.StartDate > today);

    private async Task SaveOrConflictAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("changed", "Someone else changed this request a moment ago. Refresh to see the latest version.");
        }
    }

    public static LeaveRequestDto ToDto(LeaveRequest r, DateOnly today, string? decidedBy) => new(
        r.Id, r.Type, r.StartDate, r.EndDate, r.HalfDay, r.Days, r.Reason, r.Status, decidedBy, r.DecisionNote,
        r.CreatedAtUtc, r.DecidedAtUtc, CanCancel(r, today), r.Version);
}
