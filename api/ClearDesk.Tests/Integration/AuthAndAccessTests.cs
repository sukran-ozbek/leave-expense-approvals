using System.Net;
using System.Net.Http.Json;
using ClearDesk.Api.Data;

namespace ClearDesk.Tests.Integration;

public class AuthAndAccessTests : ApiTest
{
    [Fact]
    public async Task Demo_logins_work_and_me_returns_the_person()
    {
        var client = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var me = await ReadJson(await client.GetAsync("/api/auth/me"));
        Assert.Equal("Lena Hoffmann", me.GetProperty("fullName").GetString());
        Assert.Equal("Manager", me.GetProperty("role").GetString());
        Assert.Equal("Engineering", me.GetProperty("department").GetString());
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_answer()
    {
        var client = App.CreateClient();
        var wrong = await client.PostAsJsonAsync("/api/auth/login", new { email = DemoDataSeeder.EmployeeLogin, password = "nope" });
        var unknown = await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@kestrel.example", password = "nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal((await ReadJson(wrong)).GetProperty("title").GetString(), (await ReadJson(unknown)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Everything_needs_a_token()
    {
        var client = App.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/leave/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/dashboard")).StatusCode);
    }

    [Theory]
    [InlineData("/api/approvals")]
    [InlineData("/api/dashboard")]
    [InlineData("/api/dashboard/requests")]
    [InlineData("/api/admin/emails")]
    public async Task Employees_cannot_open_approver_pages(string path)
    {
        var client = await App.ClientForAsync(DemoDataSeeder.EmployeeLogin);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Only_hr_reads_the_email_log()
    {
        var manager = await App.ClientForAsync(DemoDataSeeder.ManagerLogin);
        var admin = await App.ClientForAsync(DemoDataSeeder.AdminLogin);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/admin/emails")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/admin/emails")).StatusCode);
    }

    [Fact]
    public async Task Unknown_api_paths_are_404_problems()
    {
        var client = App.CreateClient();
        var res = await client.GetAsync("/api/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
