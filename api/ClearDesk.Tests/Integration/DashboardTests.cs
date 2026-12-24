using System.Net;
using System.Text;
using ClearDesk.Api.Data;

namespace ClearDesk.Tests.Integration;

public class DashboardTests : ApiTest
{
    [Fact]
    public async Task Manager_sees_their_team_with_leave_and_expenses()
    {
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var d = await ReadJson(await lena.GetAsync("/api/dashboard?from=2026-06-01&to=2026-12-10"));
        Assert.Equal("Your team", d.GetProperty("scope").GetString());
        Assert.Equal(12, d.GetProperty("headcount").GetInt32());
        Assert.True(d.GetProperty("includesLeave").GetBoolean());
        Assert.Equal(7, d.GetProperty("leaveByMonth").GetArrayLength());
        Assert.True(d.GetProperty("kpis").GetProperty("leaveDaysTaken").GetDecimal() > 0);
        Assert.Equal(5, d.GetProperty("kpis").GetProperty("pendingApprovals").GetInt32());
    }

    [Fact]
    public async Task Finance_sees_company_expenses_but_no_leave()
    {
        var omar = await App.ClientForAsync(DemoDataSeeder.FinanceLogin);
        var d = await ReadJson(await omar.GetAsync("/api/dashboard"));
        Assert.False(d.GetProperty("includesLeave").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, d.GetProperty("kpis").GetProperty("leaveDaysTaken").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, d.GetProperty("kpis").GetProperty("sickAbsenceRate").ValueKind);
        Assert.True(d.GetProperty("kpis").GetProperty("expenseSpend").GetDecimal() > 0);

        var table = await ReadJson(await omar.GetAsync("/api/dashboard/requests?pageSize=100"));
        Assert.All(table.GetProperty("items").EnumerateArray(), r => Assert.Equal("Expense", r.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task Hr_can_filter_by_department()
    {
        var priya = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        var departments = await ReadJson(await priya.GetAsync("/api/departments"));
        var sales = departments.EnumerateArray().Single(x => x.GetProperty("name").GetString() == "Sales");
        var d = await ReadJson(await priya.GetAsync($"/api/dashboard?departmentId={sales.GetProperty("id").GetGuid()}"));
        Assert.Equal(sales.GetProperty("headcount").GetInt32(), d.GetProperty("headcount").GetInt32());
        Assert.All(d.GetProperty("spendByDepartment").EnumerateArray(), x => Assert.Equal("Sales", x.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Table_pages_and_csv_has_the_same_rows()
    {
        var priya = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        var page = await ReadJson(await priya.GetAsync("/api/dashboard/requests?kind=leave&pageSize=5&page=2&sort=employee&desc=false"));
        Assert.Equal(5, page.GetProperty("items").GetArrayLength());
        var total = page.GetProperty("total").GetInt32();

        var csv = await priya.GetAsync("/api/dashboard/requests.csv?kind=leave");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("Type,Employee,Department", lines[0]);
        Assert.Equal(total, lines.Length - 1);
    }

    [Fact]
    public async Task Ranges_are_checked()
    {
        var priya = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.GetAsync("/api/dashboard?from=2026-12-01&to=2026-11-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.GetAsync("/api/dashboard?from=2020-01-01&to=2026-11-01")).StatusCode);
    }
}
