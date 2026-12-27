using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Admin;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Auth;
using ClearDesk.Api.Features.Dashboard;
using ClearDesk.Api.Features.Expenses;
using ClearDesk.Api.Features.Leave;
using ClearDesk.Api.Features.Team;
using ClearDesk.Api.Infrastructure;
using ClearDesk.Api.Notifications;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.UseDatabaseUrlFromEnvironment();
var config = builder.Configuration;
var isTesting = builder.Environment.IsEnvironment("Testing");

// ── Options ────────────────────────────────────────────────────────────────
builder.Services.Configure<CompanyOptions>(config.GetSection(CompanyOptions.Section));
builder.Services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
builder.Services.Configure<SmtpOptions>(config.GetSection(SmtpOptions.Section));

var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (jwt.SigningKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters. Set it with the Jwt__SigningKey environment variable.");
}

// ── Database ───────────────────────────────────────────────────────────────
if (!isTesting)
{
    var connectionString = config.GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("ConnectionStrings:Default is missing. See the README for the local PostgreSQL setup.");
    }
    builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
}

// ── App services ───────────────────────────────────────────────────────────
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddScoped<LeaveService>();
builder.Services.AddScoped<ExpenseService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<Notifier>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddScoped<IPasswordHasher<Employee>, PasswordHasher<Employee>>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

if (config.GetSection(SmtpOptions.Section).Get<SmtpOptions>()?.IsConfigured == true)
{
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddScoped<IEmailSender, LogOnlyEmailSender>();
}
if (config.GetValue("Email:DispatcherEnabled", !isTesting))
{
    builder.Services.AddHostedService<OutboxDispatcher>();
}

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();

// ── Auth ───────────────────────────────────────────────────────────────────
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RoleClaimType = System.Security.Claims.ClaimTypes.Role,
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Approver, p => p.RequireRole(nameof(Role.Manager), nameof(Role.Finance), nameof(Role.Admin)))
    .AddPolicy(Policies.Dashboard, p => p.RequireRole(nameof(Role.Manager), nameof(Role.Finance), nameof(Role.Admin)))
    .AddPolicy(Policies.Finance, p => p.RequireRole(nameof(Role.Finance), nameof(Role.Admin)))
    .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(Role.Admin)));

// ── Rate limit on login ────────────────────────────────────────────────────
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = config.GetValue("RateLimits:LoginsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
});

// Uploads: receipts are capped at 5 MB; leave a little room for the multipart envelope.
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = ReceiptFiles.MaxBytes + (64 * 1024));

// ── CORS: only needed when the Angular dev server or another host calls the API ──
var allowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

// Hosts such as Render and Railway sit behind a proxy; trust its X-Forwarded-For so rate limits see the real client.
if (config.GetValue("Proxy:TrustForwardedHeaders", false))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

// ── Swagger ────────────────────────────────────────────────────────────────
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "ClearDesk API",
        Version = "v1",
        Description = "Leave requests, expense claims, two-step approvals and a KPI dashboard for 20 to 200 person companies.",
    });
    o.CustomSchemaIds(t => t.FullName?.Replace("+", ".") ?? t.Name);
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token from POST /api/auth/login.",
    });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = [],
    });
});

var app = builder.Build();

if (config.GetValue("Proxy:TrustForwardedHeaders", false))
{
    app.UseForwardedHeaders();
}
app.UseExceptionHandler();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseSwagger();
app.UseSwaggerUI(o => o.DocumentTitle = "ClearDesk API");

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/healthz", () => TypedResults.Ok(new { status = "ok" })).WithTags("Health");

app.MapAuthEndpoints();
app.MapLeaveEndpoints();
app.MapExpenseEndpoints();
app.MapReceiptEndpoints();
app.MapApprovalEndpoints();
app.MapTeamEndpoints();
app.MapDashboardEndpoints();
app.MapAdminEndpoints();

// The Angular app is copied into wwwroot for production: unknown /api paths are 404s, everything else is the app.
app.MapFallback("/api/{**path}", () => Results.Problem(title: "Not found.", statusCode: 404, type: "not_found"));
app.MapFallbackToFile("index.html");

if (!isTesting)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (config.GetValue("Database:MigrateOnStartup", true))
    {
        await db.Database.MigrateAsync();
    }
    if (config.GetValue("Demo:Seed", true))
    {
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }
}

app.Run();

public partial class Program;
