using System.Security.Cryptography;
using System.Text;
using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;
using ClearDesk.Api.Features.Leave;
using ClearDesk.Api.Infrastructure;
using ClearDesk.Api.Notifications;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClearDesk.Api.Data;

/// <summary>
/// Creates the fictional company "Kestrel Labs": 40 people in six departments, with 15 months of leave and expense history
/// around today's date, so the dashboard has something to show and every queue has work in it.
/// Same seed, same data: the random generator is fixed.
/// </summary>
public sealed class DemoDataSeeder(AppDbContext db, IClock clock, IPasswordHasher<Employee> hasher, Notifier notifier, IOptions<CompanyOptions> company)
{
    public const string DemoPassword = "demo1234";
    public const string EmployeeLogin = "sam@kestrel.example";
    public const string ManagerLogin = "lena@kestrel.example";
    public const string FinanceLogin = "omar@kestrel.example";
    public const string AdminLogin = "priya@kestrel.example";

    private readonly Random rng = new(42);
    private readonly List<Employee> people = [];
    private readonly Dictionary<string, Department> departments = [];
    private HashSet<DateOnly> holidays = [];
    private DateTime now;
    private DateOnly today;
    private ReceiptFile sharedReceipt = null!;
    private string passwordHash = "";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Employees.AnyAsync(ct))
        {
            return;
        }

        now = clock.UtcNow;
        today = company.Value.Today(now);
        passwordHash = hasher.HashPassword(new Employee(), DemoPassword);

        foreach (var year in new[] { today.Year - 1, today.Year, today.Year + 1 })
        {
            foreach (var (date, name) in HolidayCalendar.Germany(year))
            {
                db.PublicHolidays.Add(new PublicHoliday { Date = date, Name = name });
                holidays.Add(date);
            }
        }

        CreatePeople();
        sharedReceipt = Receipt("sample-receipt", "Sample receipt (fictional)");

        foreach (var person in people)
        {
            GenerateLeaveHistory(person);
            GenerateExpenseHistory(person);
        }
        await db.SaveChangesAsync(ct);

        CreateOpenWork();
        await db.SaveChangesAsync(ct);
    }

    // ── People ─────────────────────────────────────────────────────────────

    private void CreatePeople()
    {
        foreach (var name in new[] { "Engineering", "Product & Design", "Sales", "Customer Success", "Finance", "People & Operations" })
        {
            var d = new Department { Name = name };
            departments[name] = d;
            db.Departments.Add(d);
        }

        var ceo = Person("Marta Lindqvist", "marta", Role.Manager, "Chief Executive Officer", "People & Operations", null, 30);
        var priya = Person("Priya Nair", "priya", Role.Admin, "Head of People", "People & Operations", ceo);
        var omar = Person("Omar Haddad", "omar", Role.Finance, "Finance Manager", "Finance", ceo);
        var lena = Person("Lena Hoffmann", "lena", Role.Manager, "Engineering Lead", "Engineering", ceo);
        var tomas = Person("Tomás Rivera", "tomas", Role.Manager, "Head of Product & Design", "Product & Design", ceo);
        var grace = Person("Grace Mbeki", "grace", Role.Manager, "Head of Sales", "Sales", ceo);
        var daniel = Person("Daniel Kowalski", "daniel", Role.Manager, "Customer Success Lead", "Customer Success", ceo);

        Person("Julia Brenner", "julia", Role.Finance, "Finance Analyst", "Finance", omar);
        Person("Felix Wagner", "felix", Role.Employee, "Bookkeeper", "Finance", omar);
        Person("Noah Fischer", "noah", Role.Employee, "Office Manager", "People & Operations", priya);
        Person("Ines Duarte", "ines", Role.Employee, "People Partner", "People & Operations", priya);

        Person("Sam Okafor", "sam", Role.Employee, "Software Engineer", "Engineering", lena);
        Team(lena, "Engineering", ["Aylin Demir", "Jonas Becker", "Mei Chen", "Ravi Patel", "Clara Schulz", "Lukas Meyer", "Hannah Koch", "Mateo García", "Elif Yıldız", "Ben Carter", "Zoë Laurent"],
            ["Software Engineer", "Senior Software Engineer", "QA Engineer", "DevOps Engineer"]);
        Team(tomas, "Product & Design", ["Nora Albers", "Kenji Sato", "Lea Brandt", "Oscar Lund", "Amira Haddou"],
            ["Product Designer", "Product Manager", "UX Researcher"]);
        Team(grace, "Sales", ["Jakob Hartmann", "Sofia Rossi", "Ethan Brooks", "Maya Klein", "Leon Weber", "Chloé Martin", "Anton Novak", "Freya Olsen"],
            ["Account Executive", "Sales Development Rep", "Key Account Manager"]);
        Team(daniel, "Customer Success", ["Paula Richter", "Yusuf Arslan", "Emma Wilson", "Tobias Krüger", "Lina Haas"],
            ["Customer Success Manager", "Support Specialist", "Onboarding Specialist"]);
    }

    private void Team(Employee manager, string dept, string[] names, string[] titles)
    {
        for (var i = 0; i < names.Length; i++)
        {
            var slug = Slug(names[i]);
            Person(names[i], slug, Role.Employee, titles[i % titles.Length], dept, manager);
        }
    }

    private Employee Person(string name, string login, Role role, string title, string dept, Employee? manager, decimal days = 25)
    {
        var e = new Employee
        {
            FullName = name,
            Email = $"{login}@kestrel.example",
            PasswordHash = passwordHash,
            Role = role,
            JobTitle = title,
            DepartmentId = departments[dept].Id,
            Department = departments[dept],
            ManagerId = manager?.Id,
            AnnualLeaveDays = days,
        };
        people.Add(e);
        db.Employees.Add(e);
        return e;
    }

    private static string Slug(string name)
    {
        var normalized = name.Split(' ')[0].Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z')
            {
                sb.Append(c);
            }
            else if (c == 'ı')
            {
                sb.Append('i');
            }
        }
        return sb.ToString();
    }

    // ── Leave history ──────────────────────────────────────────────────────

    private void GenerateLeaveHistory(Employee e)
    {
        var start = new DateOnly(today.Year, today.Month, 1).AddMonths(-12);
        var taken = new List<(DateOnly From, DateOnly To)>();
        var usedByYear = new Dictionary<int, decimal>();

        for (var month = start; month < today.AddDays(-7); month = month.AddMonths(1))
        {
            if (rng.NextDouble() < 0.30)
            {
                var length = rng.Next(1, 6);
                var from = Weekday(month.AddDays(rng.Next(0, 24)));
                var to = AddWorkingDays(from, length - 1);
                if (to >= today || Overlaps(taken, from, to))
                {
                    continue;
                }
                var days = WorkingDays.Count(from, to, false, holidays);
                usedByYear.TryGetValue(from.Year, out var used);
                if (days == 0 || from.Year != to.Year || used + days > e.AnnualLeaveDays - 3)
                {
                    continue;
                }
                var rejected = rng.NextDouble() < 0.05;
                if (!rejected)
                {
                    usedByYear[from.Year] = used + days;
                    taken.Add((from, to));
                }
                AddLeave(e, LeaveType.Annual, from, to, false, days, rejected ? LeaveStatus.Rejected : LeaveStatus.Approved,
                    rejected ? "We have the release that week. Could you move it by a few days?" : null);
            }

            if (rng.NextDouble() < 0.09)
            {
                var from = Weekday(month.AddDays(rng.Next(0, 26)));
                var to = AddWorkingDays(from, rng.Next(0, 3));
                if (to < today && !Overlaps(taken, from, to) && from.Year == to.Year)
                {
                    taken.Add((from, to));
                    AddLeave(e, LeaveType.Sick, from, to, false, WorkingDays.Count(from, to, false, holidays), LeaveStatus.Approved, null, auto: true);
                }
            }

            if (rng.NextDouble() < 0.015)
            {
                var day = Weekday(month.AddDays(rng.Next(0, 26)));
                if (day < today && !Overlaps(taken, day, day))
                {
                    taken.Add((day, day));
                    AddLeave(e, LeaveType.Unpaid, day, day, false, 1, LeaveStatus.Approved, null);
                }
            }
        }

        // Some approved leave in the coming weeks, so the team calendar isn't empty.
        if (rng.NextDouble() < 0.35)
        {
            var from = Weekday(today.AddDays(rng.Next(3, 50)));
            var to = AddWorkingDays(from, rng.Next(0, 5));
            var days = WorkingDays.Count(from, to, false, holidays);
            usedByYear.TryGetValue(from.Year, out var used);
            if (days > 0 && from.Year == to.Year && used + days <= e.AnnualLeaveDays && !Overlaps(taken, from, to))
            {
                AddLeave(e, LeaveType.Annual, from, to, false, days, LeaveStatus.Approved, null);
            }
        }
    }

    private LeaveRequest AddLeave(Employee e, LeaveType type, DateOnly from, DateOnly to, bool half, decimal days, LeaveStatus status, string? note, bool auto = false, DateTime? created = null)
    {
        var createdAt = created ?? (auto
            ? At(from, 7.5 + rng.NextDouble())
            : At(from.AddDays(-rng.Next(5, 45)), 9 + rng.Next(0, 8)));
        if (createdAt > now)
        {
            createdAt = now.AddHours(-rng.Next(2, 30));
        }

        var r = new LeaveRequest
        {
            EmployeeId = e.Id,
            Type = type,
            StartDate = from,
            EndDate = to,
            HalfDay = half,
            Days = days,
            Status = status,
            CreatedAtUtc = createdAt,
        };
        db.LeaveRequests.Add(r);
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Leave, r.Id, e, ApprovalAction.Submitted, null, createdAt));

        if (status is LeaveStatus.Approved or LeaveStatus.Rejected)
        {
            if (auto)
            {
                r.DecidedAtUtc = createdAt;
                r.DecisionNote = "Recorded automatically: sick leave doesn't need an approval.";
            }
            else
            {
                var approver = ApproverOf(e);
                r.DecidedById = approver.Id;
                r.DecidedAtUtc = Min(createdAt.AddHours(DecisionHours()), now.AddMinutes(-30));
                r.DecisionNote = note;
                db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Leave, r.Id, approver,
                    status == LeaveStatus.Approved ? ApprovalAction.Approved : ApprovalAction.Rejected, note, r.DecidedAtUtc.Value));
            }
        }
        return r;
    }

    // ── Expense history ────────────────────────────────────────────────────

    private static readonly (ExpenseCategory Category, string Text, decimal Min, decimal Max)[] Templates =
    [
        (ExpenseCategory.Travel, "Train ticket", 39, 189),
        (ExpenseCategory.Travel, "Flight", 89, 420),
        (ExpenseCategory.Travel, "Taxi to client office", 14, 48),
        (ExpenseCategory.Accommodation, "Hotel, 1 night", 95, 210),
        (ExpenseCategory.Meals, "Lunch with client", 22, 85),
        (ExpenseCategory.Meals, "Team dinner on the road", 30, 70),
        (ExpenseCategory.Equipment, "USB-C dock", 79, 189),
        (ExpenseCategory.Equipment, "Noise-cancelling headset", 120, 290),
        (ExpenseCategory.Training, "Online course", 49, 390),
        (ExpenseCategory.Other, "Printing for workshop", 12, 60),
    ];

    private static readonly string[] TripTitles = ["Client visit", "Customer workshop", "Trade fair", "Partner meeting", "Team offsite"];
    private static readonly string[] Cities = ["Hamburg", "Munich", "Cologne", "Vienna", "Zurich", "Amsterdam", "Copenhagen", "Frankfurt"];

    private void GenerateExpenseHistory(Employee e)
    {
        var dept = e.Department!.Name;
        var perMonth = dept switch
        {
            "Sales" => 0.85,
            "Customer Success" => 0.45,
            "Engineering" => 0.25,
            _ => 0.2,
        };

        var start = new DateOnly(today.Year, today.Month, 1).AddMonths(-12);
        for (var month = start; month < today.AddDays(-3); month = month.AddMonths(1))
        {
            if (rng.NextDouble() >= perMonth)
            {
                continue;
            }
            var spent = Weekday(month.AddDays(rng.Next(0, 25)));
            if (spent >= today)
            {
                continue;
            }
            var submitted = At(spent.AddDays(rng.Next(1, 10)), 8 + rng.Next(0, 8));
            if (submitted > now.AddHours(-3))
            {
                submitted = At(spent, 16);
                if (submitted > now.AddHours(-3))
                {
                    continue;
                }
            }
            var claim = RandomClaim(e, spent);
            claim.SubmittedAtUtc = submitted;
            db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, e, ApprovalAction.Submitted, null, submitted));

            var age = now - submitted;
            var roll = rng.NextDouble();
            if (age < TimeSpan.FromHours(40) && roll < 0.5)
            {
                // Recent and still open: stays in the manager's queue.
                continue;
            }

            var manager = ApproverOf(e);
            var managerAt = Min(submitted.AddHours(DecisionHours()), now.AddMinutes(-20));
            if (roll < 0.05)
            {
                claim.Status = ExpenseStatus.Rejected;
                claim.RejectedById = manager.Id;
                claim.RejectedAtUtc = managerAt;
                claim.DecisionNote = "Please split the personal part out and resubmit.";
                db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, manager, ApprovalAction.Rejected, claim.DecisionNote, managerAt));
                continue;
            }

            claim.ManagerApprovedById = manager.Id;
            claim.ManagerApprovedAtUtc = managerAt;
            claim.Status = ExpenseStatus.Approved;
            db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, manager, ApprovalAction.Approved, null, managerAt));

            // Four eyes: the second approver is someone else in finance, or HR when finance itself claims.
            var finance = people.FirstOrDefault(p => p.Role == Role.Finance && p.Id != e.Id && p.Id != manager.Id)
                ?? people.First(p => p.Role == Role.Admin);
            var approvedAt = managerAt;
            if (claim.NeedsFinanceApproval)
            {
                approvedAt = Min(managerAt.AddHours(4 + (rng.NextDouble() * 26)), now.AddMinutes(-10));
                claim.FinanceApprovedById = finance.Id;
                claim.FinanceApprovedAtUtc = approvedAt;
                db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, finance, ApprovalAction.FinanceApproved, null, approvedAt));
            }

            if (now - approvedAt > TimeSpan.FromDays(10))
            {
                var paidAt = approvedAt.AddDays(rng.Next(2, 9));
                claim.Status = ExpenseStatus.Reimbursed;
                claim.ReimbursedAtUtc = paidAt;
                claim.ReimbursedById = finance.Id;
                db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, claim.Id, finance, ApprovalAction.Reimbursed, null, paidAt));
            }
        }
    }

    private ExpenseClaim RandomClaim(Employee e, DateOnly spent)
    {
        var city = Cities[rng.Next(Cities.Length)];
        var travel = e.Department!.Name is "Sales" or "Customer Success" || rng.NextDouble() < 0.4;
        var items = new List<(ExpenseCategory, string, decimal, DateOnly)>();
        string title;
        if (travel)
        {
            title = $"{TripTitles[rng.Next(TripTitles.Length)]}, {city}";
            items.Add((ExpenseCategory.Travel, $"Train to {city}", Amount(45, 189), spent));
            if (rng.NextDouble() < 0.6)
            {
                items.Add((ExpenseCategory.Accommodation, $"Hotel in {city}, 1 night", Amount(95, 196), spent));
            }
            items.Add((ExpenseCategory.Meals, "Lunch with client", Amount(18, 66), spent));
            if (rng.NextDouble() < 0.3)
            {
                items.Add((ExpenseCategory.Travel, "Taxi to client office", Amount(14, 48), spent));
            }
        }
        else
        {
            var t = Templates[rng.Next(6, Templates.Length)];
            title = t.Category == ExpenseCategory.Training ? $"Training: {t.Text.ToLowerInvariant()}" : t.Text;
            items.Add((t.Category, t.Text, Amount(t.Min, t.Max), spent));
        }
        return AddClaim(e, title, items);
    }

    private ExpenseClaim AddClaim(Employee e, string title, List<(ExpenseCategory Category, string Text, decimal Amount, DateOnly Date)> items, Func<int, ReceiptFile?>? receiptFor = null)
    {
        var o = company.Value;
        var policy = Features.Expenses.ExpensePolicy.Evaluate(items.Select(i => new Features.Expenses.PolicyItemInput(i.Category, i.Amount, true)).ToList(), o);
        var claim = new ExpenseClaim
        {
            EmployeeId = e.Id,
            Title = title,
            Currency = o.Currency,
            Total = policy.Total,
            NeedsFinanceApproval = policy.NeedsFinanceApproval,
            HasPolicyWarnings = policy.HasWarnings,
            Items = items.Select((i, idx) => new ExpenseItem
            {
                Date = i.Date,
                Category = i.Category,
                Amount = i.Amount,
                Description = i.Text,
                ReceiptId = i.Amount > o.ReceiptRequiredAbove ? (receiptFor?.Invoke(idx) ?? sharedReceipt).Id : null,
                PolicyWarning = policy.Warnings[idx],
            }).ToList(),
        };
        db.ExpenseClaims.Add(claim);
        return claim;
    }

    // ── Open work: what each demo login finds waiting ──────────────────────

    private void CreateOpenWork()
    {
        Employee P(string login) => people.First(p => p.Email == $"{login}@kestrel.example");
        var sam = P("sam");
        var aylin = P("aylin");
        var jonas = P("jonas");
        var mei = P("mei");
        var sofia = P("sofia");
        var kenji = P("kenji");
        var marta = P("marta");

        // Lena (manager): three leave requests and two claims.
        var (samFrom, samTo) = Span(today.AddDays(21), 5);
        Pending(sam, LeaveType.Annual, samFrom, samTo, false, "Family visit", hoursAgo: 6);

        var (aylinFrom, aylinTo) = Span(today.AddDays(8), 2);
        // Jonas is already away those days, so the approval card shows the overlap.
        var (jonasFrom, jonasTo) = Span(aylinFrom, 3);
        ClearLeave(jonas, jonasFrom, jonasTo);
        AddLeave(jonas, LeaveType.Annual, jonasFrom, jonasTo, false, WorkingDays.Count(jonasFrom, jonasTo, false, holidays),
            LeaveStatus.Approved, null, created: now.AddDays(-12));
        Pending(aylin, LeaveType.Annual, aylinFrom, aylinTo, false, null, hoursAgo: 30);

        var (meiDay, _) = Span(today.AddDays(5), 1);
        Pending(mei, LeaveType.Unpaid, meiDay, meiDay, true, "Moving flat, afternoon only", hoursAgo: 2);

        var samWorkshop = Weekday(today.AddDays(-9));
        var samClaim = AddClaim(sam, "Client workshop, Munich",
        [
            (ExpenseCategory.Travel, "Train Berlin–Munich, return", 189.40m, samWorkshop),
            (ExpenseCategory.Accommodation, "Hotel in Munich, 1 night", 214.00m, samWorkshop),
            (ExpenseCategory.Meals, "Dinner with the client team", 48.50m, samWorkshop),
        ], idx => Receipt($"munich-{idx + 1}", $"Munich workshop receipt {idx + 1} (fictional)"));
        SubmitOpen(samClaim, sam, hoursAgo: 20);

        var conference = Weekday(today.AddDays(-4));
        var aylinClaim = AddClaim(aylin, "Conference: Frontend Days",
        [
            (ExpenseCategory.Training, "Conference ticket", 690.00m, conference),
            (ExpenseCategory.Accommodation, "Hotel, night 1", 168.00m, conference),
            (ExpenseCategory.Accommodation, "Hotel, night 2", 168.00m, conference.AddDays(1)),
        ], idx => Receipt($"frontend-days-{idx + 1}", $"Conference receipt {idx + 1} (fictional)"));
        SubmitOpen(aylinClaim, aylin, hoursAgo: 4);

        // Omar (finance): one claim waiting for the second approval, three approved and waiting for payment.
        var hamburg = Weekday(today.AddDays(-12));
        var sofiaClaim = AddClaim(sofia, "Customer visits, Hamburg",
        [
            (ExpenseCategory.Travel, "Flight Berlin–Hamburg, return", 236.00m, hamburg),
            (ExpenseCategory.Accommodation, "Hotel in Hamburg, night 1", 199.00m, hamburg),
            (ExpenseCategory.Accommodation, "Hotel in Hamburg, night 2", 199.00m, hamburg.AddDays(1)),
            (ExpenseCategory.Accommodation, "Hotel in Hamburg, night 3", 199.00m, hamburg.AddDays(2)),
            (ExpenseCategory.Meals, "Client lunch (4 people)", 148.00m, hamburg),
            (ExpenseCategory.Travel, "Taxis", 63.80m, hamburg),
        ], idx => Receipt($"hamburg-{idx + 1}", $"Hamburg receipt {idx + 1} (fictional)"));
        SubmitOpen(sofiaClaim, sofia, hoursAgo: 46);
        var grace = P("grace");
        sofiaClaim.Status = ExpenseStatus.AwaitingFinance;
        sofiaClaim.ManagerApprovedById = grace.Id;
        sofiaClaim.ManagerApprovedAtUtc = now.AddHours(-20);
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, sofiaClaim.Id, grace, ApprovalAction.Approved, "Three customer visits, all booked through the travel tool.", now.AddHours(-20)));
        notifier.ExpenseNeedsFinance(sofiaClaim, sofia, people.Where(p => p.Role == Role.Finance));

        foreach (var (login, title, amount) in new[] { ("ethan", "Taxi and parking, trade fair", 86.40m), ("paula", "Onboarding visit, Vienna", 312.70m), ("ravi", "USB-C dock", 149.00m) })
        {
            var e = P(login);
            var c = AddClaim(e, title, [(amount > 200 ? ExpenseCategory.Travel : ExpenseCategory.Equipment, title, amount, Weekday(today.AddDays(-8)))]);
            c.SubmittedAtUtc = now.AddDays(-6);
            var m = ApproverOf(e);
            c.Status = ExpenseStatus.Approved;
            c.ManagerApprovedById = m.Id;
            c.ManagerApprovedAtUtc = now.AddDays(-5);
            db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, c.Id, e, ApprovalAction.Submitted, null, c.SubmittedAtUtc));
            db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, c.Id, m, ApprovalAction.Approved, null, c.ManagerApprovedAtUtc.Value));
        }

        // Priya (HR): the CEO has no manager, and Kenji's request has waited more than three days.
        var board = Weekday(today.AddDays(-3));
        var martaClaim = AddClaim(marta, "Advisory board dinner",
            [(ExpenseCategory.Meals, "Dinner, 6 people", 386.00m, board)],
            _ => Receipt("board-dinner", "Board dinner receipt (fictional)"));
        SubmitOpen(martaClaim, marta, hoursAgo: 26);

        var (kenjiFrom, kenjiTo) = Span(today.AddDays(30), 3);
        Pending(kenji, LeaveType.Annual, kenjiFrom, kenjiTo, false, "Wedding of a friend", hoursAgo: 80);
    }

    private void Pending(Employee e, LeaveType type, DateOnly from, DateOnly to, bool half, string? reason, int hoursAgo)
    {
        ClearLeave(e, from, to);
        var days = WorkingDays.Count(from, to, half, holidays);
        var created = now.AddHours(-hoursAgo);
        var r = AddLeave(e, type, from, to, half, days, LeaveStatus.Pending, null, created: created);
        r.Reason = reason;
        notifier.LeaveSubmitted(r, e, [ApproverOf(e)]);
    }

    private void SubmitOpen(ExpenseClaim c, Employee e, int hoursAgo)
    {
        c.SubmittedAtUtc = now.AddHours(-hoursAgo);
        db.ApprovalEvents.Add(Approvers.Event(SubjectKind.Expense, c.Id, e, ApprovalAction.Submitted, null, c.SubmittedAtUtc));
        notifier.ExpenseSubmitted(c, e, [ApproverOf(e)]);
    }

    /// <summary>Removes generated leave that would collide with a hand-made demo request.</summary>
    private void ClearLeave(Employee e, DateOnly from, DateOnly to)
    {
        foreach (var r in db.ChangeTracker.Entries<LeaveRequest>().Select(x => x.Entity)
            .Where(r => r.EmployeeId == e.Id && r.StartDate <= to && r.EndDate >= from && r.Status != LeaveStatus.Cancelled).ToList())
        {
            r.Status = LeaveStatus.Cancelled;
        }
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private Employee ApproverOf(Employee e) =>
        e.ManagerId is { } m ? people.First(p => p.Id == m) : people.First(p => p.Role == Role.Admin);

    private double DecisionHours() => rng.NextDouble() switch
    {
        < 0.55 => 0.5 + (rng.NextDouble() * 8),
        < 0.85 => 8 + (rng.NextDouble() * 24),
        _ => 32 + (rng.NextDouble() * 60),
    };

    private decimal Amount(decimal min, decimal max) => Math.Round(min + ((max - min) * (decimal)rng.NextDouble()), 2);

    private DateTime At(DateOnly date, double hourUtc) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddHours(hourUtc).AddMinutes(rng.Next(0, 60));

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private DateOnly Weekday(DateOnly d)
    {
        while (!WorkingDays.IsWorkingDay(d, holidays))
        {
            d = d.AddDays(1);
        }
        return d;
    }

    /// <summary>A run of working days that stays inside one year, as the request rules require.</summary>
    private (DateOnly From, DateOnly To) Span(DateOnly start, int workingDays)
    {
        var from = Weekday(start);
        var to = AddWorkingDays(from, workingDays - 1);
        if (to.Year != from.Year)
        {
            from = Weekday(new DateOnly(to.Year, 1, 4));
            to = AddWorkingDays(from, workingDays - 1);
        }
        return (from, to);
    }

    private DateOnly AddWorkingDays(DateOnly from, int extra)
    {
        var d = from;
        while (extra > 0)
        {
            d = d.AddDays(1);
            if (WorkingDays.IsWorkingDay(d, holidays))
            {
                extra--;
            }
        }
        return d;
    }

    private static bool Overlaps(List<(DateOnly From, DateOnly To)> taken, DateOnly from, DateOnly to) =>
        taken.Any(t => t.From <= to.AddDays(1) && t.To >= from.AddDays(-1));

    private ReceiptFile Receipt(string name, string text)
    {
        var bytes = MinimalPdf(text);
        var r = new ReceiptFile
        {
            UploadedById = people.FirstOrDefault()?.Id ?? Guid.Empty,
            FileName = name + ".pdf",
            ContentType = "application/pdf",
            SizeBytes = bytes.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            Content = bytes,
            UploadedAtUtc = now,
        };
        db.Receipts.Add(r);
        return r;
    }

    /// <summary>A one-page PDF with a line of text, so the demo receipts open in any viewer.</summary>
    internal static byte[] MinimalPdf(string text)
    {
        var safe = text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var stream = $"BT /F1 18 Tf 72 720 Td ({safe}) Tj 0 -28 Td /F1 11 Tf (Demo data for ClearDesk. Not a real receipt.) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            sb.Append($"{o:D10} 00000 n \n");
        }
        sb.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
