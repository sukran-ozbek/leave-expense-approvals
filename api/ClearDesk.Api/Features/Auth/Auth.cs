using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ClearDesk.Api.Features.Auth;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "cleardesk";
    public string Audience { get; set; } = "cleardesk-web";

    /// <summary>At least 32 characters. Set it from an environment variable in production.</summary>
    public string SigningKey { get; set; } = "";

    public int ExpiresMinutes { get; set; } = 480;
}

public static class Policies
{
    /// <summary>Anyone who approves something: managers, finance and admins.</summary>
    public const string Approver = "approver";

    /// <summary>The KPI dashboard.</summary>
    public const string Dashboard = "dashboard";

    public const string Finance = "finance";
    public const string Admin = "admin";
}

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResponse(string Token, DateTime ExpiresAtUtc, UserInfo User);

public sealed record UserInfo(Guid Id, string Email, string FullName, string Role, string JobTitle, string Department, string? ManagerName);

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
    }
}

/// <summary>Uses the real clock on purpose: token lifetimes are checked against real time by the JWT middleware.</summary>
public sealed class TokenService(IOptions<JwtOptions> options)
{
    public LoginResponse Issue(Employee user)
    {
        var o = options.Value;
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(o.ExpiresMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role.ToString()),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey));
        var token = new JwtSecurityToken(
            o.Issuer,
            o.Audience,
            claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, ToInfo(user));
    }

    public static UserInfo ToInfo(Employee u) =>
        new(u.Id, u.Email, u.FullName, u.Role.ToString(), u.JobTitle, u.Department?.Name ?? "", u.Manager?.FullName);
}

public static class CurrentUser
{
    public static Guid Id(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : throw new AppException(401, "unauthorized", "Please sign in again.");
    }

    /// <summary>
    /// Loads the signed-in person fresh from the database, so a role change or a deactivated account
    /// takes effect at once rather than when the token expires.
    /// </summary>
    public static async Task<Employee> RequireActorAsync(this AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var id = user.Id();
        var actor = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);
        if (actor is null || !actor.IsActive)
        {
            throw new AppException(401, "unauthorized", "Please sign in again.");
        }
        return actor;
    }
}

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest req, AppDbContext db, IPasswordHasher<Employee> hasher, TokenService tokens, CancellationToken ct) =>
        {
            var email = req.Email.Trim().ToLowerInvariant();
            var user = await db.Employees
                .Include(e => e.Department)
                .Include(e => e.Manager)
                .FirstOrDefaultAsync(e => e.Email == email, ct);

            // Same message for "no such user" and "wrong password", so the form can't be used to find accounts.
            if (user is null || !user.IsActive || hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
            {
                return Results.Problem(title: "Email or password is incorrect.", statusCode: 401, type: "invalid_credentials");
            }

            return Results.Ok(tokens.Issue(user));
        })
        .Validate<LoginRequest>()
        .RequireRateLimiting("login")
        .AllowAnonymous()
        .Produces<LoginResponse>();

        group.MapGet("/me", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var id = principal.Id();
            var user = await db.Employees.AsNoTracking()
                .Include(e => e.Department)
                .Include(e => e.Manager)
                .FirstOrDefaultAsync(e => e.Id == id && e.IsActive, ct);
            return user is null ? Results.Unauthorized() : Results.Ok(TokenService.ToInfo(user));
        })
        .RequireAuthorization()
        .Produces<UserInfo>();
    }
}
