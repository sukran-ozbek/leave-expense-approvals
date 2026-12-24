using System.Security.Claims;
using System.Text;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Features.Leave;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Features.Dashboard;

public sealed record DashboardFilter(DateOnly From, DateOnly To, Guid? DepartmentId);

/// <summary>
/// Loads the rows a person may see, then hands them to the pure calculators.
/// Managers see their direct reports, finance sees every expense but no leave (sick leave is health data), HR sees everything.
/// Everything is loaded into memory: a 200-person company makes a few thousand requests a year, well within one query.
/// </summary>
public sealed class DashboardService(AppDbContext db, IClock clock, IOptions<CompanyOptions> company)
{
    public const int MaxRangeDays = 731;

    public sealed record Scope(string Name, bool IncludeLeave, bool IncludeExpenses, List<Employee> People);

    public async Task<Scope> ScopeAsync(Employee actor, Guid? departmentId, CancellationToken ct)
    {
        var q = db.Employees.AsNoTracking().Include(e => e.Department).Where(e => e.IsActive);
        (string name, bool leave, bool expenses) scope = actor.Role switch
        {
            Role.Admin => ("Company", true, true),
            Role.Finance => ("Company (expenses)", false, true),
            Role.Manager => ("Your team", true, true),
            _ => throw AppException.Forbidden("The dashboard is for managers, finance and HR."),
        };
        if (actor.Role == Role.Manager)
        {
            q = q.Where(e => e.ManagerId == actor.Id);
        }
        if (departmentId is { } d)
        {
            q = q.Where(e => e.DepartmentId == d);
        }
        return new Scope(scope.name, scope.leave, scope.expenses, await q.ToListAsync(ct));
    }

    public async Task<(List<LeaveRow> Leave, List<ExpenseRow> Expenses)> RowsAsync(Scope scope, DashboardFilter f, CancellationToken ct)
    {
        Validate(f);
        var ids = scope.People.Select(p => p.Id).ToList();
        var people = scope.People.ToDictionary(p => p.Id);

        var leave = new List<LeaveRow>();
        if (scope.IncludeLeave)
        {
            var rows = await db.LeaveRequests.AsNoTracking()
                .Where(r => ids.Contains(r.EmployeeId) && r.StartDate >= f.From && r.StartDate <= f.To)
                .ToListAsync(ct);
            leave = rows.Select(r =>
            {
                var e = people[r.EmployeeId];
                return new LeaveRow(r.Id, r.EmployeeId, e.FullName, e.Department?.Name ?? "", r.Type, r.StartDate, r.EndDate, r.Days,
                    r.Status, r.CreatedAtUtc, r.DecidedAtUtc, r.DecidedById is not null);
            }).ToList();
        }

        var expenses = new List<ExpenseRow>();
        if (scope.IncludeExpenses)
        {
            var zone = company.Value.Zone();
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(f.From.ToDateTime(TimeOnly.MinValue), zone);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(f.To.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
            var claims = await db.ExpenseClaims.AsNoTracking()
                .Include(c => c.Items)
                .Where(c => ids.Contains(c.EmployeeId) && c.SubmittedAtUtc >= fromUtc && c.SubmittedAtUtc < toUtc)
                .AsSplitQuery()
                .ToListAsync(ct);
            expenses = claims.Select(c =>
            {
                var e = people[c.EmployeeId];
                return new ExpenseRow(c.Id, c.EmployeeId, e.FullName, e.Department?.Name ?? "", c.Title, c.Status, c.Total, c.HasPolicyWarnings,
                    DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(c.SubmittedAtUtc, zone)), c.SubmittedAtUtc,
                    c.Status == ExpenseStatus.Rejected ? c.RejectedAtUtc : c.FullyApprovedAtUtc,
                    c.Items.Select(i => new ExpenseLine(i.Category, i.Amount)).ToList());
            }).ToList();
        }

        return (leave, expenses);
    }

    public async Task<DashboardData> BuildAsync(Employee actor, DashboardFilter f, CancellationToken ct)
    {
        var scope = await ScopeAsync(actor, f.DepartmentId, ct);
        var (leave, expenses) = await RowsAsync(scope, f, ct);

        var holidays = (await db.PublicHolidays.AsNoTracking()
            .Where(h => h.Date >= f.From && h.Date <= f.To)
            .Select(h => h.Date)
            .ToListAsync(ct)).ToHashSet();

        // The pending numbers are the actor's own queue, so "3 waiting" on the dashboard matches the Approvals page.
        var now = clock.UtcNow;
        var queue = await ApprovalEndpoints.BuildQueueAsync(db, actor, now, ct);
        var waiting = queue.Leave.Select(l => l.WaitingHours).Concat(queue.Expenses.Select(e => e.WaitingHours)).ToList();
        var ids = scope.People.Select(p => p.Id).ToList();
        var awaitingPayment = scope.IncludeExpenses
            ? await db.ExpenseClaims.AsNoTracking().Where(c => c.Status == ExpenseStatus.Approved && ids.Contains(c.EmployeeId)).SumAsync(c => c.Total, ct)
            : 0m;

        return KpiCalculator.Calculate(new DashboardInput(
            f.From, f.To, scope.Name, scope.IncludeLeave, scope.IncludeExpenses, company.Value.Currency,
            scope.People.Count, WorkingDays.CountInRange(f.From, f.To, holidays), leave, expenses,
            new PendingSnapshot(queue.Leave.Count + queue.Expenses.Count, waiting.Count > 0 ? waiting.Max() : null, awaitingPayment)));
    }

    private static void Validate(DashboardFilter f)
    {
        if (f.To < f.From)
        {
            throw AppException.BadRequest("invalid_range", "The end date can't be before the start date.");
        }
        if (f.To.DayNumber - f.From.DayNumber > MaxRangeDays)
        {
            throw AppException.BadRequest("range_too_long", "Pick a range of up to two years.");
        }
    }

    public DashboardFilter Defaults(DateOnly? from, DateOnly? to, Guid? departmentId)
    {
        var today = company.Value.Today(clock.UtcNow);
        var end = to ?? today;
        var start = from ?? new DateOnly(end.Year, end.Month, 1).AddMonths(-5);
        return new DashboardFilter(start, end, departmentId);
    }
}

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/dashboard").WithTags("Dashboard").RequireAuthorization(Policies.Dashboard);

        group.MapGet("/", async (DateOnly? from, DateOnly? to, Guid? departmentId, ClaimsPrincipal user, AppDbContext db, DashboardService dashboard, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            return Results.Ok(await dashboard.BuildAsync(actor, dashboard.Defaults(from, to, departmentId), ct));
        })
        .Produces<DashboardData>();

        group.MapGet("/requests", async (
            DateOnly? from, DateOnly? to, Guid? departmentId, string? kind, string? status, string? search, string? sort, bool? desc, int? page, int? pageSize,
            ClaimsPrincipal user, AppDbContext db, DashboardService dashboard, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var scope = await dashboard.ScopeAsync(actor, departmentId, ct);
            var (leave, expenses) = await dashboard.RowsAsync(scope, dashboard.Defaults(from, to, departmentId), ct);
            var query = new TableQuery(kind, status, search, sort, desc ?? true, page ?? 1, pageSize ?? 10);
            return Results.Ok(RequestTable.Paginate(RequestTable.Build(leave, expenses), query));
        })
        .Produces<PagedResult<RequestRow>>();

        group.MapGet("/requests.csv", async (
            DateOnly? from, DateOnly? to, Guid? departmentId, string? kind, string? status, string? search, string? sort, bool? desc,
            ClaimsPrincipal user, AppDbContext db, DashboardService dashboard, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var scope = await dashboard.ScopeAsync(actor, departmentId, ct);
            var filter = dashboard.Defaults(from, to, departmentId);
            var (leave, expenses) = await dashboard.RowsAsync(scope, filter, ct);
            var rows = RequestTable.Filter(RequestTable.Build(leave, expenses), new TableQuery(kind, status, search, sort, desc ?? true, 1, int.MaxValue));
            var csv = Csv.Write(RequestTable.CsvHeader, RequestTable.CsvRows(rows));
            // UTF-8 with BOM so Excel shows names like "Zoë" correctly.
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"requests-{filter.From:yyyy-MM-dd}-to-{filter.To:yyyy-MM-dd}.csv");
        });
    }
}
