using System.Globalization;
using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Infrastructure;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ClearDesk.Api.Notifications;

public class SmtpOptions
{
    public const string Section = "Smtp";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "ClearDesk";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress);
}

public interface IEmailSender
{
    /// <summary>True when the message really left; false when it was only logged (demo mode).</summary>
    Task<bool> SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Demo mode: nothing leaves the server, so a public demo never emails strangers.</summary>
public sealed class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger) : IEmailSender
{
    public Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        logger.LogInformation("Email (not sent, demo mode) to {To}: {Subject}", message.To, message.Subject);
        return Task.FromResult(false);
    }
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options) : IEmailSender
{
    public async Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = options.Value;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.Body };

        using var client = new SmtpClient();
        await client.ConnectAsync(o.Host, o.Port, SecureSocketOptions.StartTlsWhenAvailable, ct);
        if (!string.IsNullOrEmpty(o.User))
        {
            await client.AuthenticateAsync(o.User, o.Password, ct);
        }
        await client.SendAsync(mime, ct);
        await client.DisconnectAsync(true, ct);
        return true;
    }
}

/// <summary>
/// Writes notification emails into the outbox. The caller saves them in the same SaveChanges as the change itself,
/// so "approved" and "email to the employee" are stored together or not at all.
/// </summary>
public sealed class Notifier(AppDbContext db, IClock clock, IOptions<CompanyOptions> company)
{
    private CompanyOptions C => company.Value;

    public void LeaveSubmitted(LeaveRequest r, Employee requester, IEnumerable<Employee> approvers)
    {
        foreach (var a in approvers)
        {
            Add(a.Email,
                $"{requester.FullName} asked for {Days(r.Days)} of {Label(r.Type)}",
                $"""
                Hi {First(a)},

                {requester.FullName} asked for {Label(r.Type)}: {Period(r)} ({Days(r.Days)}).
                {(string.IsNullOrWhiteSpace(r.Reason) ? "" : $"Note: {r.Reason}\n")}
                You can approve or decline it here: {C.PublicSiteUrl}/approvals
                """);
        }
    }

    public void SickLeaveRecorded(LeaveRequest r, Employee requester, IEnumerable<Employee> approvers)
    {
        foreach (var a in approvers)
        {
            Add(a.Email,
                $"{requester.FullName} is off sick",
                $"""
                Hi {First(a)},

                {requester.FullName} recorded sick leave: {Period(r)} ({Days(r.Days)}). Sick leave doesn't need an approval; this is for your planning.

                Team calendar: {C.PublicSiteUrl}/calendar
                """);
        }
    }

    public void LeaveDecided(LeaveRequest r, Employee requester, Employee approver)
    {
        var approved = r.Status == LeaveStatus.Approved;
        Add(requester.Email,
            approved ? $"Your leave is approved: {Period(r)}" : $"Your leave request was declined: {Period(r)}",
            $"""
            Hi {First(requester)},

            {approver.FullName} {(approved ? "approved" : "declined")} your {Label(r.Type)} request for {Period(r)} ({Days(r.Days)}).
            {(string.IsNullOrWhiteSpace(r.DecisionNote) ? "" : $"Their note: {r.DecisionNote}\n")}
            Your requests: {C.PublicSiteUrl}/leave
            """);
    }

    public void LeaveCancelled(LeaveRequest r, Employee requester, IEnumerable<Employee> approvers)
    {
        foreach (var a in approvers)
        {
            Add(a.Email,
                $"{requester.FullName} cancelled leave: {Period(r)}",
                $"""
                Hi {First(a)},

                {requester.FullName} cancelled their {Label(r.Type)} for {Period(r)}. Nothing to do; the days are back in their balance.
                """);
        }
    }

    public void ExpenseSubmitted(ExpenseClaim c, Employee claimant, IEnumerable<Employee> approvers)
    {
        foreach (var a in approvers)
        {
            Add(a.Email,
                $"{claimant.FullName} submitted an expense claim: {Money(c.Total)}",
                $"""
                Hi {First(a)},

                {claimant.FullName} submitted "{c.Title}" for {Money(c.Total)} ({c.Items.Count} item{(c.Items.Count == 1 ? "" : "s")}).
                {(c.HasPolicyWarnings ? "Some items are over the policy limit; they're marked on the claim.\n" : "")}{(c.NeedsFinanceApproval ? "After your approval, finance gives a second approval because of the amount.\n" : "")}
                Review it here: {C.PublicSiteUrl}/approvals
                """);
        }
    }

    public void ExpenseNeedsFinance(ExpenseClaim c, Employee claimant, IEnumerable<Employee> finance)
    {
        foreach (var f in finance)
        {
            Add(f.Email,
                $"Expense claim waiting for finance approval: {Money(c.Total)}",
                $"""
                Hi {First(f)},

                {claimant.FullName}'s claim "{c.Title}" for {Money(c.Total)} has their manager's approval and needs yours.

                Review it here: {C.PublicSiteUrl}/approvals
                """);
        }
    }

    public void ExpenseDecided(ExpenseClaim c, Employee claimant, Employee decider)
    {
        var approved = c.Status == ExpenseStatus.Approved;
        var progressed = c.Status == ExpenseStatus.AwaitingFinance;
        var subject = c.Status switch
        {
            ExpenseStatus.Approved => $"Your expense claim is approved: {Money(c.Total)}",
            ExpenseStatus.AwaitingFinance => $"Your manager approved your claim; finance is next",
            _ => $"Your expense claim was declined: {c.Title}",
        };
        var line = approved
            ? "It's approved and goes into the next reimbursement run."
            : progressed
                ? "Because of the amount, finance gives a second approval before it's paid."
                : "It was declined.";
        Add(claimant.Email, subject,
            $"""
            Hi {First(claimant)},

            {decider.FullName} reviewed "{c.Title}" ({Money(c.Total)}). {line}
            {(string.IsNullOrWhiteSpace(c.DecisionNote) ? "" : $"Their note: {c.DecisionNote}\n")}
            Your claims: {C.PublicSiteUrl}/expenses
            """);
    }

    public void ExpenseReimbursed(ExpenseClaim c, Employee claimant)
    {
        Add(claimant.Email,
            $"Reimbursed: {Money(c.Total)}",
            $"""
            Hi {First(claimant)},

            Finance marked "{c.Title}" as paid: {Money(c.Total)}. It should reach your account with the next bank transfer.
            """);
    }

    private void Add(string to, string subject, string body) => db.Emails.Add(new EmailMessage
    {
        To = to,
        Subject = subject,
        Body = body.Replace("\n\n\n", "\n\n").TrimEnd() + $"\n\n{C.Name} · ClearDesk\n",
        CreatedAtUtc = clock.UtcNow,
    });

    private static string First(Employee e) => e.FullName.Split(' ')[0];

    internal static string Label(LeaveType t) => t switch
    {
        LeaveType.Annual => "annual leave",
        LeaveType.Sick => "sick leave",
        _ => "unpaid leave",
    };

    internal static string Days(decimal d) => d == 1 ? "1 day" : $"{d.ToString("0.#", CultureInfo.InvariantCulture)} days";

    internal static string Period(LeaveRequest r)
    {
        var start = r.StartDate.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
        if (r.StartDate == r.EndDate)
        {
            return r.HalfDay ? $"{start} (half day)" : start;
        }
        return $"{start} to {r.EndDate.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    private string Money(decimal amount) => $"{C.Currency} {amount.ToString("N2", CultureInfo.InvariantCulture)}";
}

/// <summary>
/// Sends what's in the outbox every few seconds. A failure is retried up to five times, then marked failed and shown on the
/// admin's Emails page. This runs as one instance; with several, claim rows with SELECT … FOR UPDATE SKIP LOCKED.
/// </summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    public const int MaxAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await DispatchBatchAsync(
                    scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                    scope.ServiceProvider.GetRequiredService<IEmailSender>(),
                    scope.ServiceProvider.GetRequiredService<IClock>(),
                    stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Outbox dispatch failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
        }
    }

    public static async Task<int> DispatchBatchAsync(AppDbContext db, IEmailSender sender, IClock clock, CancellationToken ct)
    {
        var batch = await db.Emails
            .Where(m => m.State == EmailState.Pending)
            .OrderBy(m => m.CreatedAtUtc)
            .Take(20)
            .ToListAsync(ct);

        foreach (var message in batch)
        {
            message.Attempts++;
            try
            {
                var sent = await sender.SendAsync(message, ct);
                message.State = sent ? EmailState.Sent : EmailState.LoggedOnly;
                message.SentAtUtc = clock.UtcNow;
                message.LastError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (message.Attempts >= MaxAttempts)
                {
                    message.State = EmailState.Failed;
                }
            }
        }

        await db.SaveChangesAsync(ct);
        return batch.Count;
    }
}
