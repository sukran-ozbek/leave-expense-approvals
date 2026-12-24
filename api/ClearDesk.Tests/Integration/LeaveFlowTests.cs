using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Tests.Integration;

public class LeaveFlowTests : ApiTest
{
    private static object Leave(DateOnly start, DateOnly end, string type = "Annual", bool half = false, string? reason = null) =>
        new { type, startDate = start, endDate = end, halfDay = half, reason };

    private static async Task<JsonElement> QueueItem(HttpClient approver, string employee) =>
        (await ReadJson(await approver.GetAsync("/api/approvals"))).GetProperty("leave").EnumerateArray()
            .First(x => x.GetProperty("employeeName").GetString() == employee);

    [Fact]
    public async Task Request_approve_and_the_balance_and_email_follow()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var start = FutureMonday(10);

        var before = await ReadJson(await sam.GetAsync($"/api/leave/balance?year={start.Year}"));
        var created = await sam.PostAsJsonAsync("/api/leave", Leave(start, start.AddDays(4), reason: "Ski week"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await ReadJson(created);
        Assert.Equal(5, body.GetProperty("days").GetDecimal());
        Assert.Equal("Pending", body.GetProperty("status").GetString());

        var pendingBalance = await ReadJson(await sam.GetAsync($"/api/leave/balance?year={start.Year}"));
        Assert.Equal(before.GetProperty("available").GetDecimal() - 5, pendingBalance.GetProperty("available").GetDecimal());

        var item = (await ReadJson(await lena.GetAsync("/api/approvals"))).GetProperty("leave").EnumerateArray()
            .First(x => x.GetProperty("id").GetGuid() == body.GetProperty("id").GetGuid());
        Assert.Equal("Ski week", item.GetProperty("reason").GetString());

        var decided = await lena.PostAsJsonAsync($"/api/approvals/leave/{item.GetProperty("id").GetGuid()}", new { decision = "Approve", version = 0 });
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);

        var after = await ReadJson(await sam.GetAsync($"/api/leave/balance?year={start.Year}"));
        Assert.Equal(before.GetProperty("approved").GetDecimal() + 5, after.GetProperty("approved").GetDecimal());

        var emails = await App.WithDbAsync(db => db.Emails.Where(e => e.To == DemoDataSeeder.EmployeeLogin).Select(e => e.Subject).ToListAsync());
        Assert.Contains(emails, s => s.StartsWith("Your leave is approved"));
        var events = await App.WithDbAsync(db => db.ApprovalEvents.Where(e => e.SubjectId == body.GetProperty("id").GetGuid()).Select(e => e.Action).ToListAsync());
        Assert.Equal([ApprovalAction.Submitted, ApprovalAction.Approved], events);
    }

    [Fact]
    public async Task Weekends_and_holidays_are_not_charged()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        // 22 March to 2 April 2027: two weeks, with Good Friday and Easter Monday.
        var preview = await ReadJson(await sam.GetAsync("/api/leave/preview?start=2027-03-22&end=2027-04-02"));
        Assert.Equal(8, preview.GetProperty("days").GetDecimal());
        Assert.Equal(2, preview.GetProperty("holidaysInRange").GetArrayLength());
    }

    [Fact]
    public async Task Overlapping_requests_are_refused()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var start = FutureMonday(12);
        Assert.Equal(HttpStatusCode.Created, (await sam.PostAsJsonAsync("/api/leave", Leave(start, start.AddDays(2)))).StatusCode);
        var again = await sam.PostAsJsonAsync("/api/leave", Leave(start.AddDays(2), start.AddDays(3)));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("overlap", (await ReadJson(again)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task You_cannot_book_more_than_you_have()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var start = new DateOnly(2027, 5, 3);
        var res = await sam.PostAsJsonAsync("/api/leave", Leave(start, start.AddDays(52)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("not_enough_days", (await ReadJson(res)).GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("2026-12-28", "2027-01-05", false)] // crosses the year
    [InlineData("2027-02-01", "2027-02-02", true)] // half day over two days
    [InlineData("2027-02-05", "2027-02-01", false)] // end before start
    public async Task Invalid_ranges_are_validation_errors(string start, string end, bool half)
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var res = await sam.PostAsJsonAsync("/api/leave", Leave(DateOnly.Parse(start), DateOnly.Parse(end), half: half));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("validation_failed", (await ReadJson(res)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Annual_leave_cannot_start_in_the_past_but_sick_leave_can()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lastMonday = new DateOnly(2026, 12, 7);
        var annual = await sam.PostAsJsonAsync("/api/leave", Leave(lastMonday, lastMonday));
        Assert.Equal("in_the_past", (await ReadJson(annual)).GetProperty("type").GetString());

        await App.WithDbAsync(async db =>
        {
            // Make sure the demo data has nothing on that day for Sam.
            var samId = (await db.Employees.FirstAsync(e => e.Email == DemoDataSeeder.EmployeeLogin)).Id;
            db.LeaveRequests.RemoveRange(db.LeaveRequests.Where(r => r.EmployeeId == samId && r.StartDate <= lastMonday && r.EndDate >= lastMonday));
            return await db.SaveChangesAsync();
        });
        var sick = await sam.PostAsJsonAsync("/api/leave", Leave(lastMonday, lastMonday, type: "Sick"));
        Assert.Equal(HttpStatusCode.Created, sick.StatusCode);
        Assert.Equal("Approved", (await ReadJson(sick)).GetProperty("status").GetString());

        var managerMail = await App.WithDbAsync(db => db.Emails.AnyAsync(e => e.To == DemoDataSeeder.ManagerLogin && e.Subject == "Sam Okafor is off sick"));
        Assert.True(managerMail);
    }

    [Fact]
    public async Task Declining_needs_a_reason()
    {
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var item = await QueueItem(lena, "Aylin Demir");
        var res = await lena.PostAsJsonAsync($"/api/approvals/leave/{item.GetProperty("id").GetGuid()}", new { decision = "Reject", version = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task A_second_decision_on_the_same_version_is_a_conflict()
    {
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var priya = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        var item = await QueueItem(lena, "Aylin Demir");
        var id = item.GetProperty("id").GetGuid();

        var first = await lena.PostAsJsonAsync($"/api/approvals/leave/{id}", new { decision = "Approve", version = 0 });
        var second = await priya.PostAsJsonAsync($"/api/approvals/leave/{id}", new { decision = "Reject", note = "No", version = 0 });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Another_manager_cannot_decide_and_nobody_approves_themselves()
    {
        var grace = await App.ClientForAsync("grace@kestrel.example");
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var item = await QueueItem(lena, "Aylin Demir");
        var res = await grace.PostAsJsonAsync($"/api/approvals/leave/{item.GetProperty("id").GetGuid()}", new { decision = "Approve", version = 0 });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        var start = FutureMonday(14);
        var own = await ReadJson(await lena.PostAsJsonAsync("/api/leave", Leave(start, start)));
        var self = await lena.PostAsJsonAsync($"/api/approvals/leave/{own.GetProperty("id").GetGuid()}", new { decision = "Approve", version = 0 });
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
    }

    [Fact]
    public async Task Approved_future_leave_can_be_cancelled_and_the_manager_is_told()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var start = FutureMonday(16);
        var created = await ReadJson(await sam.PostAsJsonAsync("/api/leave", Leave(start, start.AddDays(1))));
        var id = created.GetProperty("id").GetGuid();
        await lena.PostAsJsonAsync($"/api/approvals/leave/{id}", new { decision = "Approve", version = 0 });

        var cancelled = await sam.PostAsync($"/api/leave/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal("Cancelled", (await ReadJson(cancelled)).GetProperty("status").GetString());
        Assert.True(await App.WithDbAsync(db => db.Emails.AnyAsync(e => e.To == DemoDataSeeder.ManagerLogin && e.Subject.StartsWith("Sam Okafor cancelled"))));

        var twice = await sam.PostAsync($"/api/leave/{id}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
    }

    [Fact]
    public async Task Hr_sees_requests_without_a_manager_and_ones_waiting_over_three_days()
    {
        var priya = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        var queue = await ReadJson(await priya.GetAsync("/api/approvals"));
        var kenji = queue.GetProperty("leave").EnumerateArray().Single(x => x.GetProperty("employeeName").GetString() == "Kenji Sato");
        Assert.True(kenji.GetProperty("escalated").GetBoolean());
        Assert.Contains(queue.GetProperty("expenses").EnumerateArray(), x => x.GetProperty("employeeName").GetString() == "Marta Lindqvist");
    }

    [Fact]
    public async Task Approval_card_shows_who_else_is_away()
    {
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var item = await QueueItem(lena, "Aylin Demir");
        Assert.Contains("Jonas Becker", item.GetProperty("alsoAway").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task Colleagues_see_away_while_the_manager_sees_sick_leave()
    {
        var lastMonday = new DateOnly(2026, 12, 7);
        await App.WithDbAsync(async db =>
        {
            var mei = await db.Employees.FirstAsync(e => e.Email == "mei@kestrel.example");
            db.LeaveRequests.Add(new LeaveRequest
            {
                EmployeeId = mei.Id, Type = LeaveType.Sick, StartDate = lastMonday, EndDate = lastMonday, Days = 1,
                Status = LeaveStatus.Approved, CreatedAtUtc = AppFactory.Now, DecidedAtUtc = AppFactory.Now,
            });
            return await db.SaveChangesAsync();
        });

        static async Task<IEnumerable<string>> Labels(HttpClient c) =>
            (await ReadJson(await c.GetAsync("/api/team/calendar?month=2026-12"))).GetProperty("people").EnumerateArray()
                .Single(p => p.GetProperty("name").GetString() == "Mei Chen")
                .GetProperty("entries").EnumerateArray()
                .Where(e => e.GetProperty("startDate").GetString() == "2026-12-07")
                .Select(e => e.GetProperty("label").GetString()!);

        Assert.Contains("Away", await Labels(await App.ClientForAsync(DemoDataSeeder.EmployeeLogin)));
        Assert.Contains("Sick leave", await Labels(await App.ClientForAsync(DemoDataSeeder.ManagerLogin)));
    }
}
