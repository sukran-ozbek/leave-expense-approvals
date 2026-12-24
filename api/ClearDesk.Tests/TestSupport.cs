using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClearDesk.Tests;

public sealed class TestClock(DateTime utcNow) : IClock
{
    public DateTime UtcNow { get; set; } = utcNow;
}

/// <summary>
/// The real app in memory: in-memory database, frozen clock (a Thursday morning in Berlin), demo company seeded,
/// and no background email sender, so tests read the outbox directly.
/// </summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    public static readonly DateTime Now = new(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);

    private readonly string dbName = "cleardesk-" + Guid.NewGuid();

    public TestClock Clock { get; } = new(Now);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-that-is-long-enough-1234567890");
        builder.UseSetting("RateLimits:LoginsPerMinute", "1000");
        builder.ConfigureServices(services =>
        {
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    public async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }

    public async Task<HttpClient> ClientForAsync(string email)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { email, password = DemoDataSeeder.DemoPassword });
        res.EnsureSuccessStatusCode();
        var login = await res.Content.ReadFromJsonAsync<LoginResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public Task<Employee> EmployeeAsync(string login) =>
        WithDbAsync(db => db.Employees.AsNoTracking().FirstAsync(e => e.Email == $"{login}@kestrel.example"));
}

public abstract class ApiTest : IAsyncLifetime
{
    protected AppFactory App { get; } = new();

    public Task InitializeAsync() => App.SeedAsync();

    public async Task DisposeAsync() => await App.DisposeAsync();

    protected static async Task<T> Read<T>(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<T>(AppFactory.Json))!;

    protected static async Task<JsonElement> ReadJson(HttpResponseMessage res) =>
        await res.Content.ReadFromJsonAsync<JsonElement>(AppFactory.Json);

    /// <summary>The next Monday after the frozen "today", far enough ahead to be free in the demo data.</summary>
    protected static DateOnly FutureMonday(int weeksAhead)
    {
        var d = DateOnly.FromDateTime(AppFactory.Now).AddDays(7 * weeksAhead);
        while (d.DayOfWeek != DayOfWeek.Monday)
        {
            d = d.AddDays(1);
        }
        return d;
    }
}
