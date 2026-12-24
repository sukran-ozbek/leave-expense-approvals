using ClearDesk.Api.Data;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ClearDesk.Tests.Unit;

public class OutboxTests
{
    private sealed class FakeSender(Func<EmailMessage, bool> behaviour) : IEmailSender
    {
        public List<string> Sent { get; } = [];

        public Task<bool> SendAsync(EmailMessage message, CancellationToken ct)
        {
            var result = behaviour(message);
            Sent.Add(message.To);
            return Task.FromResult(result);
        }
    }

    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static readonly TestClock Clock = new(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task Sends_pending_messages_oldest_first_and_marks_them()
    {
        using var db = Db();
        db.Emails.AddRange(
            new EmailMessage { To = "b@x.example", CreatedAtUtc = Clock.UtcNow.AddMinutes(-1) },
            new EmailMessage { To = "a@x.example", CreatedAtUtc = Clock.UtcNow.AddMinutes(-5) },
            new EmailMessage { To = "done@x.example", State = EmailState.Sent, CreatedAtUtc = Clock.UtcNow.AddMinutes(-9) });
        await db.SaveChangesAsync();

        var sender = new FakeSender(_ => true);
        var count = await OutboxDispatcher.DispatchBatchAsync(db, sender, Clock, default);

        Assert.Equal(2, count);
        Assert.Equal(["a@x.example", "b@x.example"], sender.Sent);
        Assert.All(db.Emails.Where(e => e.To != "done@x.example"), e => Assert.Equal(EmailState.Sent, e.State));
    }

    [Fact]
    public async Task Demo_mode_marks_messages_as_logged_only()
    {
        using var db = Db();
        db.Emails.Add(new EmailMessage { To = "a@x.example", CreatedAtUtc = Clock.UtcNow });
        await db.SaveChangesAsync();

        await OutboxDispatcher.DispatchBatchAsync(db, new FakeSender(_ => false), Clock, default);

        Assert.Equal(EmailState.LoggedOnly, db.Emails.Single().State);
    }

    [Fact]
    public async Task Failures_are_retried_then_marked_failed()
    {
        using var db = Db();
        db.Emails.Add(new EmailMessage { To = "a@x.example", CreatedAtUtc = Clock.UtcNow });
        await db.SaveChangesAsync();
        var sender = new FakeSender(_ => throw new InvalidOperationException("SMTP said no"));

        for (var i = 1; i < OutboxDispatcher.MaxAttempts; i++)
        {
            await OutboxDispatcher.DispatchBatchAsync(db, sender, Clock, default);
            Assert.Equal(EmailState.Pending, db.Emails.Single().State);
        }
        await OutboxDispatcher.DispatchBatchAsync(db, sender, Clock, default);

        var message = db.Emails.Single();
        Assert.Equal(EmailState.Failed, message.State);
        Assert.Equal(OutboxDispatcher.MaxAttempts, message.Attempts);
        Assert.Equal("SMTP said no", message.LastError);
    }
}
