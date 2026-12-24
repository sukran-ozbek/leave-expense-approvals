using System.Globalization;
using System.Security.Claims;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Features.Team;

public sealed record CalendarEntry(DateOnly StartDate, DateOnly EndDate, bool HalfDay, string Label, LeaveStatus Status);

public sealed record CalendarPerson(Guid Id, string Name, string JobTitle, bool IsMe, IReadOnlyList<CalendarEntry> Entries);

public sealed record TeamCalendar(string Month, DateOnly From, DateOnly To, Guid DepartmentId, string Department, IReadOnlyList<PublicHoliday> Holidays, IReadOnlyList<CalendarPerson> People);

public sealed record DepartmentDto(Guid Id, string Name, int Headcount);

public static class TeamEndpoints
{
    public static void MapTeamEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/departments", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Departments.AsNoTracking()
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentDto(d.Id, d.Name, db.Employees.Count(e => e.DepartmentId == d.Id && e.IsActive)))
                .ToListAsync(ct)))
            .WithTags("Team")
            .RequireAuthorization()
            .Produces<IEnumerable<DepartmentDto>>();

        app.MapGet("/api/team/calendar", async (string? month, Guid? departmentId, ClaimsPrincipal user, AppDbContext db, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var first = ParseMonth(month) ?? StartOfMonth(company.Value.Today(clock.UtcNow));
            var last = first.AddMonths(1).AddDays(-1);

            // Everyone sees their own department. HR can look at any.
            var deptId = actor.Role == Role.Admin && departmentId is { } requested ? requested : actor.DepartmentId;
            var dept = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deptId, ct)
                ?? throw AppException.NotFound("The department");

            var people = await db.Employees.AsNoTracking()
                .Where(e => e.DepartmentId == deptId && e.IsActive)
                .OrderBy(e => e.FullName)
                .ToListAsync(ct);
            var ids = people.Select(p => p.Id).ToList();

            var leave = await db.LeaveRequests.AsNoTracking()
                .Where(r => ids.Contains(r.EmployeeId)
                    && (r.Status == LeaveStatus.Approved || r.Status == LeaveStatus.Pending)
                    && r.StartDate <= last && r.EndDate >= first)
                .OrderBy(r => r.StartDate)
                .ToListAsync(ct);

            var holidays = await db.PublicHolidays.AsNoTracking()
                .Where(h => h.Date >= first && h.Date <= last)
                .OrderBy(h => h.Date)
                .ToListAsync(ct);

            var result = people.Select(p =>
            {
                var details = ApprovalRules.CanSeeLeaveDetails(actor, p);
                var entries = leave
                    .Where(r => r.EmployeeId == p.Id && (r.Status == LeaveStatus.Approved || details))
                    .Select(r => new CalendarEntry(r.StartDate, r.EndDate, r.HalfDay, details ? Label(r.Type) : "Away", r.Status))
                    .ToList();
                return new CalendarPerson(p.Id, p.FullName, p.JobTitle, p.Id == actor.Id, entries);
            }).ToList();

            return Results.Ok(new TeamCalendar(first.ToString("yyyy-MM", CultureInfo.InvariantCulture), first, last, dept.Id, dept.Name, holidays, result));
        })
        .WithTags("Team")
        .RequireAuthorization()
        .Produces<TeamCalendar>();
    }

    internal static string Label(LeaveType t) => t switch
    {
        LeaveType.Annual => "Annual leave",
        LeaveType.Sick => "Sick leave",
        _ => "Unpaid leave",
    };

    internal static DateOnly StartOfMonth(DateOnly d) => new(d.Year, d.Month, 1);

    internal static DateOnly? ParseMonth(string? month) =>
        DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
