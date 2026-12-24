using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClearDesk.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Tests.Integration;

public class ExpenseFlowTests : ApiTest
{
    private static readonly DateOnly Yesterday = DateOnly.FromDateTime(AppFactory.Now).AddDays(-1);

    private static async Task<Guid> Upload(HttpClient client, byte[] bytes, string name = "receipt.pdf")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", name);
        var res = await client.PostAsync("/api/receipts", form);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await ReadJson(res)).GetProperty("id").GetGuid();
    }

    private static byte[] Pdf(string text) => DemoDataSeeder.MinimalPdf(text);

    private static object Claim(string title, params object[] items) => new { title, items };

    private static object Item(decimal amount, string category = "Travel", Guid? receipt = null, string description = "Train") =>
        new { date = Yesterday, category, amount, description, receiptId = receipt };

    private static async Task<JsonElement> Submit(HttpClient client, object claim)
    {
        var res = await client.PostAsJsonAsync("/api/expenses", claim);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return await ReadJson(res);
    }

    [Fact]
    public async Task Small_claim_needs_only_the_manager()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var receipt = await Upload(sam, Pdf("Lunch"));

        var claim = await Submit(sam, Claim("Lunch with a customer", Item(72.50m, "Meals", receipt, "Lunch"), Item(12m, description: "Bus")));
        Assert.Equal(84.50m, claim.GetProperty("total").GetDecimal());
        Assert.False(claim.GetProperty("needsFinanceApproval").GetBoolean());
        Assert.True(claim.GetProperty("hasPolicyWarnings").GetBoolean());

        var id = claim.GetProperty("id").GetGuid();
        var res = await lena.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 0 });
        Assert.Equal("Approved", (await ReadJson(res)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Large_claim_goes_manager_then_finance_then_payment()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var omar = await App.ClientForAsync(DemoDataSeeder.FinanceLogin);
        var julia = await App.ClientForAsync("julia@kestrel.example");

        var claim = await Submit(sam, Claim("Conference", Item(650m, "Training", await Upload(sam, Pdf("Ticket")), "Ticket")));
        var id = claim.GetProperty("id").GetGuid();
        Assert.True(claim.GetProperty("needsFinanceApproval").GetBoolean());

        // Finance can't skip the manager.
        Assert.Equal(HttpStatusCode.Forbidden, (await omar.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 0 })).StatusCode);

        var step1 = await ReadJson(await lena.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 0 }));
        Assert.Equal("AwaitingFinance", step1.GetProperty("status").GetString());

        // The manager can't give the second approval too.
        Assert.Equal(HttpStatusCode.Forbidden, (await lena.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 1 })).StatusCode);

        var financeQueue = await ReadJson(await omar.GetAsync("/api/approvals"));
        Assert.Contains(financeQueue.GetProperty("expenses").EnumerateArray(), x => x.GetProperty("id").GetGuid() == id && x.GetProperty("step").GetString() == "Finance");

        var step2 = await ReadJson(await omar.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 1 }));
        Assert.Equal("Approved", step2.GetProperty("status").GetString());

        var paid = await julia.PostAsJsonAsync($"/api/expenses/{id}/reimburse", new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var body = await ReadJson(paid);
        Assert.Equal("Reimbursed", body.GetProperty("status").GetString());
        Assert.Equal(["Submitted", "Approved", "FinanceApproved", "Reimbursed"],
            body.GetProperty("history").EnumerateArray().Select(h => h.GetProperty("action").GetString()));

        var subjects = await App.WithDbAsync(db => db.Emails.Where(e => e.To == DemoDataSeeder.EmployeeLogin).Select(e => e.Subject).ToListAsync());
        Assert.Contains(subjects, s => s.StartsWith("Reimbursed:"));
        Assert.True(await App.WithDbAsync(db => db.Emails.AnyAsync(e => e.To == DemoDataSeeder.FinanceLogin && e.Subject.StartsWith("Expense claim waiting for finance"))));
    }

    [Fact]
    public async Task Items_over_25_need_a_receipt()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var res = await sam.PostAsJsonAsync("/api/expenses", Claim("Taxi", Item(25m), Item(40m)));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var problem = await ReadJson(res);
        Assert.Equal("receipt_required", problem.GetProperty("type").GetString());
        Assert.Contains("item 2", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Receipts_cannot_be_borrowed_or_reused()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var aylin = await App.ClientForAsync("aylin@kestrel.example");
        var receipt = await Upload(sam, Pdf("Hotel"));

        var borrowed = await aylin.PostAsJsonAsync("/api/expenses", Claim("Hotel", Item(120m, "Accommodation", receipt, "Hotel")));
        Assert.Equal("receipt_not_found", (await ReadJson(borrowed)).GetProperty("type").GetString());

        await Submit(sam, Claim("Hotel", Item(120m, "Accommodation", receipt, "Hotel")));
        var twice = await sam.PostAsJsonAsync("/api/expenses", Claim("Hotel again", Item(120m, "Accommodation", receipt, "Hotel")));
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
    }

    [Fact]
    public async Task Receipt_files_are_checked_by_content_and_size()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);

        using var html = new MultipartFormDataContent { { new ByteArrayContent("<html><script>alert(1)</script>"u8.ToArray()), "file", "receipt.pdf" } };
        var refused = await sam.PostAsync("/api/receipts", html);
        Assert.Equal("unsupported_type", (await ReadJson(refused)).GetProperty("type").GetString());

        var big = new byte[(5 * 1024 * 1024) + 1];
        "%PDF-"u8.CopyTo(big);
        using var large = new MultipartFormDataContent { { new ByteArrayContent(big), "file", "big.pdf" } };
        var tooLarge = await sam.PostAsync("/api/receipts", large);
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
    }

    [Fact]
    public async Task Receipts_are_visible_to_the_owner_and_approvers_only()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var aylin = await App.ClientForAsync("aylin@kestrel.example");
        var omar = await App.ClientForAsync(DemoDataSeeder.FinanceLogin);
        var receipt = await Upload(sam, Pdf("Train"), "Train <ticket>.pdf");

        // Not on a claim yet: only Sam.
        Assert.Equal(HttpStatusCode.OK, (await sam.GetAsync($"/api/receipts/{receipt}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await lena.GetAsync($"/api/receipts/{receipt}")).StatusCode);

        await Submit(sam, Claim("Train", Item(80m, receipt: receipt)));
        var file = await lena.GetAsync($"/api/receipts/{receipt}");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("application/pdf", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Train ticket.pdf", file.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal(HttpStatusCode.OK, (await omar.GetAsync($"/api/receipts/{receipt}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await aylin.GetAsync($"/api/receipts/{receipt}")).StatusCode);
    }

    [Fact]
    public async Task Colleagues_cannot_open_each_others_claims()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var aylin = await App.ClientForAsync("aylin@kestrel.example");
        var claim = await Submit(sam, Claim("Bus", Item(9m)));
        var id = claim.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await aylin.GetAsync($"/api/expenses/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await sam.GetAsync($"/api/expenses/{id}")).StatusCode);
    }

    [Fact]
    public async Task Claims_can_be_withdrawn_until_they_are_approved()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var lena = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var first = await Submit(sam, Claim("Bus", Item(9m)));
        var res = await sam.PostAsync($"/api/expenses/{first.GetProperty("id").GetGuid()}/cancel", null);
        Assert.Equal("Cancelled", (await ReadJson(res)).GetProperty("status").GetString());

        var second = await Submit(sam, Claim("Bus", Item(9m)));
        var id = second.GetProperty("id").GetGuid();
        await lena.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 0 });
        Assert.Equal(HttpStatusCode.Conflict, (await sam.PostAsync($"/api/expenses/{id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Future_and_very_old_items_are_refused()
    {
        var sam = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        var today = DateOnly.FromDateTime(AppFactory.Now);
        var future = await sam.PostAsJsonAsync("/api/expenses", new { title = "x", items = new[] { new { date = today.AddDays(1), category = "Travel", amount = 10m, description = "x" } } });
        var old = await sam.PostAsJsonAsync("/api/expenses", new { title = "x", items = new[] { new { date = today.AddDays(-120), category = "Travel", amount = 10m, description = "x" } } });
        Assert.Equal("future_date", (await ReadJson(future)).GetProperty("type").GetString());
        Assert.Equal("too_old", (await ReadJson(old)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Nobody_marks_their_own_claim_paid()
    {
        var omar = await App.ClientForAsync(DemoDataSeeder.FinanceLogin);
        var marta = await App.ClientForAsync("marta@kestrel.example");
        var claim = await Submit(omar, Claim("Taxi", Item(18m)));
        var id = claim.GetProperty("id").GetGuid();
        await marta.PostAsJsonAsync($"/api/approvals/expenses/{id}", new { decision = "Approve", version = 0 });
        var res = await omar.PostAsJsonAsync($"/api/expenses/{id}/reimburse", new { version = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }
}
