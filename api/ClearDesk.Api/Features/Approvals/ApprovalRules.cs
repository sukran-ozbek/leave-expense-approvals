using ClearDesk.Api.Domain;

namespace ClearDesk.Api.Features.Approvals;

/// <summary>
/// Who may decide what. Kept pure so every rule has a unit test.
/// The basics: nobody approves their own request; the direct manager decides first; the admin (HR) covers people with no manager
/// and can step in when a manager is away; finance gives the second approval on large claims and pays them out,
/// and the finance approver can't be the same person who gave the first approval.
/// </summary>
public static class ApprovalRules
{
    public static bool CanDecideLeave(Employee actor, Employee requester) =>
        actor.Id != requester.Id && (requester.ManagerId == actor.Id || actor.Role == Role.Admin);

    public static bool CanDecideExpense(Employee actor, Employee claimant, ExpenseClaim claim) => claim.Status switch
    {
        ExpenseStatus.Submitted => actor.Id != claimant.Id && (claimant.ManagerId == actor.Id || actor.Role == Role.Admin),
        ExpenseStatus.AwaitingFinance =>
            actor.Id != claimant.Id
            && actor.Id != claim.ManagerApprovedById
            && actor.Role is Role.Finance or Role.Admin,
        _ => false,
    };

    public static bool CanReimburse(Employee actor, ExpenseClaim claim) =>
        claim.Status == ExpenseStatus.Approved
        && actor.Id != claim.EmployeeId
        && actor.Role is Role.Finance or Role.Admin;

    /// <summary>The claimant, their manager, finance and admins can open a claim and its receipts.</summary>
    public static bool CanViewExpense(Employee actor, Employee claimant) =>
        actor.Id == claimant.Id || claimant.ManagerId == actor.Id || actor.Role is Role.Finance or Role.Admin;

    /// <summary>The requester, their manager and admins see the leave type; colleagues only see "Away" (sick leave is health data).</summary>
    public static bool CanSeeLeaveDetails(Employee actor, Employee requester) =>
        actor.Id == requester.Id || requester.ManagerId == actor.Id || actor.Role == Role.Admin;
}
