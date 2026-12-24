using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Dashboard;

namespace ClearDesk.Tests.Unit;

public class RequestTableTests
{
    private static readonly DateTime T = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

    private static List<RequestRow> Rows()
    {
        var leave = new[]
        {
            new LeaveRow(Guid.NewGuid(), Guid.NewGuid(), "Mei Chen", "Engineering", LeaveType.Annual, new(2026, 11, 9), new(2026, 11, 11), 3, LeaveStatus.Approved, T, T.AddHours(5), true),
            new LeaveRow(Guid.NewGuid(), Guid.NewGuid(), "Ravi Patel", "Engineering", LeaveType.Sick, new(2026, 11, 3), new(2026, 11, 3), 1, LeaveStatus.Approved, T.AddDays(1), T.AddDays(1), false),
        };
        var expenses = new[]
        {
            new ExpenseRow(Guid.NewGuid(), Guid.NewGuid(), "Sofia Rossi", "Sales", "Client visit, Vienna", ExpenseStatus.Submitted, 320.5m, true, new(2026, 11, 4), T.AddDays(2), null, []),
            new ExpenseRow(Guid.NewGuid(), Guid.NewGuid(), "Ethan Brooks", "Sales", "Taxi", ExpenseStatus.Reimbursed, 40m, false, new(2026, 11, 1), T.AddDays(-1), T.AddDays(-1).AddHours(3), []),
        };
        return RequestTable.Build(leave, expenses).ToList();
    }

    private static TableQuery Q(string? kind = null, string? status = null, string? search = null, string? sort = null, bool desc = true, int page = 1, int size = 10) =>
        new(kind, status, search, sort, desc, page, size);

    [Fact]
    public void Builds_one_row_per_request_with_readable_details()
    {
        var rows = Rows();
        Assert.Equal(4, rows.Count);
        var mei = rows.Single(r => r.Employee == "Mei Chen");
        Assert.Equal("Annual leave", mei.Summary);
        Assert.Equal("2026-11-09 to 2026-11-11", mei.Period);
        Assert.Equal(5, mei.ApprovalHours);
        Assert.Null(rows.Single(r => r.Employee == "Ravi Patel").ApprovalHours); // automatic, no approval time
    }

    [Fact]
    public void Filters_by_kind_status_and_search()
    {
        Assert.Equal(2, RequestTable.Filter(Rows(), Q(kind: "expense")).Count());
        Assert.Equal(3, RequestTable.Filter(Rows(), Q(status: "Approved,Reimbursed")).Count());
        Assert.Equal("Sofia Rossi", RequestTable.Filter(Rows(), Q(search: "vienna")).Single().Employee);
    }

    [Fact]
    public void Sorts_newest_first_by_default()
    {
        var names = RequestTable.Filter(Rows(), Q()).Select(r => r.Employee).ToList();
        Assert.Equal(["Sofia Rossi", "Ravi Patel", "Mei Chen", "Ethan Brooks"], names);
    }

    [Fact]
    public void Sorts_by_amount_with_days_for_leave()
    {
        var names = RequestTable.Filter(Rows(), Q(sort: "amount", desc: false)).Select(r => r.Employee).ToList();
        Assert.Equal(["Ravi Patel", "Mei Chen", "Ethan Brooks", "Sofia Rossi"], names);
    }

    [Fact]
    public void Pages_and_clamps_the_page_size()
    {
        var page = RequestTable.Paginate(Rows(), Q(page: 2, size: 3));
        Assert.Equal(4, page.Total);
        Assert.Single(page.Items);

        var big = RequestTable.Paginate(Rows(), Q(size: 10_000));
        Assert.Equal(RequestTable.MaxPageSize, big.PageSize);
    }
}
