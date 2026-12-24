using ClearDesk.Api.Domain;
using FluentValidation;

namespace ClearDesk.Api.Features.Leave;

public sealed record CreateLeaveRequest(LeaveType Type, DateOnly StartDate, DateOnly EndDate, bool HalfDay, string? Reason);

public sealed record LeaveRequestDto(
    Guid Id,
    LeaveType Type,
    DateOnly StartDate,
    DateOnly EndDate,
    bool HalfDay,
    decimal Days,
    string? Reason,
    LeaveStatus Status,
    string? DecidedBy,
    string? DecisionNote,
    DateTime CreatedAtUtc,
    DateTime? DecidedAtUtc,
    bool CanCancel,
    int Version);

public sealed record LeavePreview(decimal Days, IReadOnlyList<string> HolidaysInRange, LeaveBalance Balance);

public sealed record DecisionRequest(Decision Decision, string? Note, int Version);

public enum Decision
{
    Approve,
    Reject,
}

public sealed class CreateLeaveRequestValidator : AbstractValidator<CreateLeaveRequest>
{
    public CreateLeaveRequestValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.EndDate)
            .GreaterThanOrEqualTo(x => x.StartDate).WithMessage("The end date can't be before the start date.");
        RuleFor(x => x.EndDate)
            .Must((x, end) => end.Year == x.StartDate.Year)
            .WithMessage("A request can't cross into the next year. Please split it into two requests, one for each year's allowance.");
        RuleFor(x => x.HalfDay)
            .Must((x, half) => !half || x.StartDate == x.EndDate)
            .WithMessage("A half day can only be a single day.");
        RuleFor(x => x.EndDate)
            .Must((x, end) => end.DayNumber - x.StartDate.DayNumber <= 60)
            .WithMessage("A single request can cover at most 60 calendar days. Please contact HR for longer leave.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class DecisionRequestValidator : AbstractValidator<DecisionRequest>
{
    public DecisionRequestValidator()
    {
        RuleFor(x => x.Decision).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Note)
            .NotEmpty().When(x => x.Decision == Decision.Reject)
            .WithMessage("Please add a short reason when you decline, so the person knows what to change.");
    }
}
