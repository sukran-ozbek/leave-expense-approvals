using System.Globalization;
using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Dashboard;

public sealed record RequestRow(
    string Kind,
    Guid Id,
    string Employee,
    string Department,
    string Summary,
    string Period,
    decimal? Days,
    decimal? Amount,
    string Status,
    DateTime SubmittedAtUtc,
    DateTime? DecidedAtUtc,
    double? ApprovalHours,
    bool OverPolicy);

public sealed record TableQuery(string? Kind, string? Status, string? Search, string? Sort, bool Descending, int Page, int PageSize);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int PageNumber, int PageSize);

/// <summary>One list of leave and expense requests for the dashboard table and the CSV export.</summary>
public static class RequestTable
{
    public const int MaxPageSize = 100;

    public static IEnumerable<RequestRow> Build(IEnumerable<LeaveRow> leave, IEnumerable<ExpenseRow> expenses) =>
        leave.Select(r => new RequestRow(
                "Leave", r.Id, r.Employee, r.Department,
                r.Type switch { LeaveType.Annual => "Annual leave", LeaveType.Sick => "Sick leave", _ => "Unpaid leave" },
                r.StartDate == r.EndDate ? D(r.StartDate) : $"{D(r.StartDate)} to {D(r.EndDate)}",
                r.Days, null, r.Status.ToString(), r.CreatedAtUtc, r.DecidedAtUtc,
                r.DecidedByPerson && r.DecidedAtUtc is { } d ? Math.Round((d - r.CreatedAtUtc).TotalHours, 1) : null,
                false))
            .Concat(expenses.Select(c => new RequestRow(
                "Expense", c.Id, c.Employee, c.Department, c.Title, D(c.SubmittedOn), null, c.Total,
                c.Status.ToString(), c.SubmittedAtUtc, c.FinalDecisionAtUtc,
                c.FinalDecisionAtUtc is { } f ? Math.Round((f - c.SubmittedAtUtc).TotalHours, 1) : null,
                c.HasPolicyWarnings)));

    public static IEnumerable<RequestRow> Filter(IEnumerable<RequestRow> rows, TableQuery q)
    {
        if (!string.IsNullOrWhiteSpace(q.Kind))
        {
            rows = rows.Where(r => r.Kind.Equals(q.Kind, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(q.Status))
        {
            var statuses = q.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            rows = rows.Where(r => statuses.Contains(r.Status, StringComparer.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            rows = rows.Where(r => r.Employee.Contains(s, StringComparison.OrdinalIgnoreCase) || r.Summary.Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        Func<RequestRow, object?> key = (q.Sort ?? "").ToLowerInvariant() switch
        {
            "employee" => r => r.Employee,
            "department" => r => r.Department,
            "amount" => r => r.Amount ?? r.Days,
            "status" => r => r.Status,
            "approvalhours" => r => r.ApprovalHours,
            _ => r => r.SubmittedAtUtc,
        };
        // Ties broken by id so paging is stable.
        return q.Descending
            ? rows.OrderByDescending(key).ThenBy(r => r.Id)
            : rows.OrderBy(key).ThenBy(r => r.Id);
    }

    public static PagedResult<RequestRow> Paginate(IEnumerable<RequestRow> rows, TableQuery q)
    {
        var size = Math.Clamp(q.PageSize, 1, MaxPageSize);
        var page = Math.Max(1, q.Page);
        var list = Filter(rows, q).ToList();
        return new PagedResult<RequestRow>(list.Skip((page - 1) * size).Take(size).ToList(), list.Count, page, size);
    }

    public static readonly string[] CsvHeader =
        ["Type", "Employee", "Department", "Details", "Period", "Days", "Amount", "Status", "Submitted (UTC)", "Decided (UTC)", "Approval hours", "Over policy"];

    public static IEnumerable<object?[]> CsvRows(IEnumerable<RequestRow> rows) => rows.Select(r => new object?[]
    {
        r.Kind, r.Employee, r.Department, r.Summary, r.Period, r.Days, r.Amount, r.Status, r.SubmittedAtUtc, r.DecidedAtUtc, r.ApprovalHours,
        r.OverPolicy ? "yes" : "",
    });

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
