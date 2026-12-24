using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Api.Features.Admin;

public sealed record EmailDto(Guid Id, string To, string Subject, string Body, EmailState State, int Attempts, string? LastError, DateTime CreatedAtUtc, DateTime? SentAtUtc);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").WithTags("Admin").RequireAuthorization(Policies.Admin);

        // Every notification the system wrote: in demo mode this is where you read them, since nothing is sent.
        group.MapGet("/emails", async (int? take, AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Emails.AsNoTracking()
                .OrderByDescending(e => e.CreatedAtUtc)
                .Take(Math.Clamp(take ?? 50, 1, 200))
                .Select(e => new EmailDto(e.Id, e.To, e.Subject, e.Body, e.State, e.Attempts, e.LastError, e.CreatedAtUtc, e.SentAtUtc))
                .ToListAsync(ct)))
            .Produces<IEnumerable<EmailDto>>();

        group.MapGet("/people", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Employees.AsNoTracking()
                .OrderBy(e => e.Department!.Name).ThenBy(e => e.FullName)
                .Select(e => new
                {
                    e.Id,
                    e.FullName,
                    e.Email,
                    Role = e.Role.ToString(),
                    e.JobTitle,
                    Department = e.Department!.Name,
                    Manager = e.Manager == null ? null : e.Manager.FullName,
                    e.AnnualLeaveDays,
                    e.IsActive,
                })
                .ToListAsync(ct)));
    }
}
