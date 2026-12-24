using System.Security.Claims;
using ClearDesk.Api.Data;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Expenses;

public static class ExpenseEndpoints
{
    public static void MapExpenseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/expenses").WithTags("Expenses").RequireAuthorization();

        group.MapGet("/policy", (IOptions<CompanyOptions> company) => Results.Ok(new
        {
            company.Value.Currency,
            company.Value.FinanceApprovalThreshold,
            company.Value.ReceiptRequiredAbove,
            company.Value.CategoryLimits,
            MaxAgeDays = ExpenseService.MaxAgeDays,
        }));

        group.MapGet("/mine", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var id = user.Id();
            var rows = await db.ExpenseClaims.AsNoTracking()
                .Where(c => c.EmployeeId == id)
                .OrderByDescending(c => c.SubmittedAtUtc)
                .Take(200)
                .Select(c => new ExpenseSummaryDto(c.Id, c.Title, c.Status, c.Total, c.Currency, c.Items.Count, c.HasPolicyWarnings, c.SubmittedAtUtc))
                .ToListAsync(ct);
            return Results.Ok(rows);
        })
        .Produces<IEnumerable<ExpenseSummaryDto>>();

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, ExpenseService expenses, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var claim = await expenses.FindAsync(id, ct);
            // 404 rather than 403, so ids of other people's claims can't be probed.
            if (claim is null || !ApprovalRules.CanViewExpense(actor, claim.Employee!))
            {
                throw AppException.NotFound("The claim");
            }
            return Results.Ok(await expenses.ToDtoAsync(claim, ct));
        })
        .Produces<ExpenseClaimDto>();

        group.MapPost("/", async (CreateExpenseClaim req, ClaimsPrincipal user, AppDbContext db, ExpenseService expenses, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var claim = await expenses.CreateAsync(actor, req, ct);
            var loaded = await expenses.FindAsync(claim.Id, ct);
            return Results.Created($"/api/expenses/{claim.Id}", await expenses.ToDtoAsync(loaded!, ct));
        })
        .Validate<CreateExpenseClaim>()
        .Produces<ExpenseClaimDto>(StatusCodes.Status201Created);

        group.MapPost("/{id:guid}/cancel", async (Guid id, ClaimsPrincipal user, AppDbContext db, ExpenseService expenses, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var claim = await expenses.CancelAsync(actor, id, ct);
            return Results.Ok(await expenses.ToDtoAsync(claim, ct));
        })
        .Produces<ExpenseClaimDto>();

        group.MapPost("/{id:guid}/reimburse", async (Guid id, ReimburseRequest req, ClaimsPrincipal user, AppDbContext db, ExpenseService expenses, CancellationToken ct) =>
        {
            var actor = await db.RequireActorAsync(user, ct);
            var claim = await expenses.ReimburseAsync(actor, id, req.Version, ct);
            return Results.Ok(await expenses.ToDtoAsync(claim, ct));
        })
        .RequireAuthorization(Policies.Finance)
        .Produces<ExpenseClaimDto>();
    }
}
