namespace ClearDesk.Api.Domain;

/// <summary>One role per person. Managers, finance and admins also use the employee screens for their own requests.</summary>
public enum Role
{
    Employee,
    Manager,
    Finance,
    Admin,
}

public enum LeaveType
{
    Annual,
    Sick,
    Unpaid,
}

public enum LeaveStatus
{
    Pending,
    Approved,
    Rejected,
    Cancelled,
}

public enum ExpenseCategory
{
    Travel,
    Accommodation,
    Meals,
    Equipment,
    Training,
    Other,
}

/// <summary>
/// Submitted → (manager) → AwaitingFinance when the total needs a second approval → Approved → Reimbursed.
/// Rejected and Cancelled are final.
/// </summary>
public enum ExpenseStatus
{
    Submitted,
    AwaitingFinance,
    Approved,
    Reimbursed,
    Rejected,
    Cancelled,
}

public enum SubjectKind
{
    Leave,
    Expense,
}

public enum ApprovalAction
{
    Submitted,
    Approved,
    FinanceApproved,
    Rejected,
    Cancelled,
    Reimbursed,
}

public enum EmailState
{
    Pending,
    Sent,
    LoggedOnly,
    Failed,
}

public class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
}

public class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
    public string JobTitle { get; set; } = "";

    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }

    /// <summary>Approves this person's leave and expenses. Null for the top of the company: the admin (HR) approves those.</summary>
    public Guid? ManagerId { get; set; }
    public Employee? Manager { get; set; }

    /// <summary>Paid annual leave days per calendar year.</summary>
    public decimal AnnualLeaveDays { get; set; } = 25;

    public bool IsActive { get; set; } = true;
}

public class PublicHoliday
{
    public DateOnly Date { get; set; }
    public string Name { get; set; } = "";
}

public class LeaveRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public LeaveType Type { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Only allowed for a single day.</summary>
    public bool HalfDay { get; set; }

    /// <summary>Working days, without weekends and public holidays. Stored so later holiday changes don't rewrite history.</summary>
    public decimal Days { get; set; }

    public string? Reason { get; set; }
    public LeaveStatus Status { get; set; } = LeaveStatus.Pending;

    public Guid? DecidedById { get; set; }
    public Employee? DecidedBy { get; set; }
    public string? DecisionNote { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }

    /// <summary>Optimistic concurrency: two approvers deciding at once can't both win.</summary>
    public int Version { get; set; }
}

public class ExpenseClaim
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public string Title { get; set; } = "";
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Submitted;
    public decimal Total { get; set; }
    public string Currency { get; set; } = "EUR";

    /// <summary>Set at submission from the company threshold, so a later policy change doesn't move claims already in the queue.</summary>
    public bool NeedsFinanceApproval { get; set; }
    public bool HasPolicyWarnings { get; set; }

    public DateTime SubmittedAtUtc { get; set; }

    public Guid? ManagerApprovedById { get; set; }
    public DateTime? ManagerApprovedAtUtc { get; set; }
    public Guid? FinanceApprovedById { get; set; }
    public DateTime? FinanceApprovedAtUtc { get; set; }
    public Guid? RejectedById { get; set; }
    public DateTime? RejectedAtUtc { get; set; }
    public DateTime? ReimbursedAtUtc { get; set; }
    public Guid? ReimbursedById { get; set; }
    public string? DecisionNote { get; set; }

    public List<ExpenseItem> Items { get; set; } = [];

    public int Version { get; set; }

    /// <summary>When the last approval step was taken: the end of the approval clock.</summary>
    public DateTime? FullyApprovedAtUtc => Status is ExpenseStatus.Approved or ExpenseStatus.Reimbursed
        ? (FinanceApprovedAtUtc ?? ManagerApprovedAtUtc)
        : null;
}

public class ExpenseItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClaimId { get; set; }
    public DateOnly Date { get; set; }
    public ExpenseCategory Category { get; set; }
    public decimal Amount { get; set; }
    public string Description { get; set; } = "";
    public Guid? ReceiptId { get; set; }
    public ReceiptFile? Receipt { get; set; }

    /// <summary>Over the category limit. Shown to approvers; it doesn't block the claim.</summary>
    public string? PolicyWarning { get; set; }
}

/// <summary>Receipts live in the database: small (5 MB cap), backed up with everything else, and free hosts have no lasting disk.</summary>
public class ReceiptFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UploadedById { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public DateTime UploadedAtUtc { get; set; }
}

/// <summary>Who did what, and when. Never updated, only added to.</summary>
public class ApprovalEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public SubjectKind Subject { get; set; }
    public Guid SubjectId { get; set; }
    public Guid ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public ApprovalAction Action { get; set; }
    public string? Note { get; set; }
    public DateTime AtUtc { get; set; }
}

/// <summary>Outbox: written in the same transaction as the change it reports, sent by a background service.</summary>
public class EmailMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string To { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public EmailState State { get; set; } = EmailState.Pending;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
}
