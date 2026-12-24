namespace ClearDesk.Api.Domain;

public class CompanyOptions
{
    public const string Section = "Company";

    public string Name { get; set; } = "Kestrel Labs";
    public string Currency { get; set; } = "EUR";

    /// <summary>IANA time zone used for "today" and for dates in emails.</summary>
    public string TimeZone { get; set; } = "Europe/Berlin";

    /// <summary>Claims at or above this total need a finance approval after the manager's.</summary>
    public decimal FinanceApprovalThreshold { get; set; } = 500m;

    /// <summary>Items above this amount need a receipt.</summary>
    public decimal ReceiptRequiredAbove { get; set; } = 25m;

    /// <summary>Per-item limits by category. Going over adds a warning for the approver; it doesn't block.</summary>
    public Dictionary<string, decimal> CategoryLimits { get; set; } = new()
    {
        ["Meals"] = 60m,
        ["Accommodation"] = 180m,
        ["Equipment"] = 400m,
        ["Training"] = 1500m,
    };

    /// <summary>How far ahead leave can be requested.</summary>
    public int MaxMonthsAhead { get; set; } = 12;

    /// <summary>Used in email links.</summary>
    public string PublicSiteUrl { get; set; } = "http://localhost:4200";

    public TimeZoneInfo Zone() => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    public DateOnly Today(DateTime utcNow) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcNow, Zone()));
}
