using System.Security.Claims;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Features.Leave;

public static class LeaveEndpoints
{
    public static void MapLeaveEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/leave").WithTags("Leave").RequireAuthorization();

        group.MapGet("/balance", async (int? year, ClaimsPrincipal user, AppDbContext db, LeaveService leave, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            return Results.Ok(await leave.BalanceAsync(actor, year ?? company.Value.Today(clock.UtcNow).Year, ct));
        })
        .Produces<LeaveBalance>();

        group.MapGet("/preview", async (DateOnly start, DateOnly end, bool? halfDay, ClaimsPrincipal user, AppDbContext db, LeaveService leave, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            return Results.Ok(await leave.PreviewAsync(actor, start, end, halfDay ?? false, ct));
        })
        .Produces<LeavePreview>();

        group.MapGet("/mine", async (ClaimsPrincipal user, AppDbContext db, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var id = user.Id();
            var today = company.Value.Today(clock.UtcNow);
            var rows = await db.LeaveRequests.AsNoTracking()
                .Where(r => r.EmployeeId == id)
                .OrderByDescending(r => r.StartDate)
                .Take(200)
                .Select(r => new { Request = r, DecidedBy = r.DecidedBy == null ? null : r.DecidedBy.FullName })
                .ToListAsync(ct);
            return Results.Ok(rows.Select(x => LeaveService.ToDto(x.Request, today, x.DecidedBy)));
        })
        .Produces<IEnumerable<LeaveRequestDto>>();

        group.MapPost("/", async (CreateLeaveRequest req, ClaimsPrincipal user, AppDbContext db, LeaveService leave, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var created = await leave.CreateAsync(actor, req, ct);
            return Results.Created($"/api/leave/{created.Id}", LeaveService.ToDto(created, company.Value.Today(clock.UtcNow), null));
        })
        .Validate<CreateLeaveRequest>()
        .Produces<LeaveRequestDto>(StatusCodes.Status201Created);

        group.MapPost("/{id:guid}/cancel", async (Guid id, ClaimsPrincipal user, AppDbContext db, LeaveService leave, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var r = await leave.CancelAsync(actor, id, ct);
            return Results.Ok(LeaveService.ToDto(r, company.Value.Today(clock.UtcNow), null));
        })
        .Produces<LeaveRequestDto>();

        app.MapGet("/api/holidays", async (int? year, AppDbContext db, IClock clock, IOptions<CompanyOptions> company, CancellationToken ct) =>
        {
            var y = year ?? company.Value.Today(clock.UtcNow).Year;
            var list = await db.PublicHolidays.AsNoTracking()
                .Where(h => h.Date >= new DateOnly(y, 1, 1) && h.Date <= new DateOnly(y, 12, 31))
                .OrderBy(h => h.Date)
                .ToListAsync(ct);
            return Results.Ok(list);
        })
        .WithTags("Leave")
        .RequireAuthorization()
        .Produces<IEnumerable<PublicHoliday>>();
    }
}
