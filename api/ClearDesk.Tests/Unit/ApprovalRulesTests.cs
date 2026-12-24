using ClearDesk.Api.Domain;
using ClearDesk.Api.Features.Approvals;

namespace ClearDesk.Tests.Unit;

public class ApprovalRulesTests
{
    private static readonly Employee Manager = new() { Role = Role.Manager };
    private static readonly Employee OtherManager = new() { Role = Role.Manager };
    private static readonly Employee Admin = new() { Role = Role.Admin };
    private static readonly Employee Finance = new() { Role = Role.Finance };
    private static readonly Employee Finance2 = new() { Role = Role.Finance };
    private static readonly Employee Colleague = new() { Role = Role.Employee };
    private static readonly Employee Worker = new() { Role = Role.Employee, ManagerId = Manager.Id };

    [Fact]
    public void The_direct_manager_decides_leave()
    {
        Assert.True(ApprovalRules.CanDecideLeave(Manager, Worker));
        Assert.False(ApprovalRules.CanDecideLeave(OtherManager, Worker));
        Assert.False(ApprovalRules.CanDecideLeave(Colleague, Worker));
    }

    [Fact]
    public void Hr_can_step_in()
    {
        Assert.True(ApprovalRules.CanDecideLeave(Admin, Worker));
    }

    [Fact]
    public void Nobody_approves_their_own_request_not_even_hr()
    {
        Assert.False(ApprovalRules.CanDecideLeave(Admin, Admin));
        var selfManaged = new Employee { Role = Role.Manager };
        selfManaged.ManagerId = selfManaged.Id;
        Assert.False(ApprovalRules.CanDecideLeave(selfManaged, selfManaged));
    }

    [Fact]
    public void Expense_first_step_is_the_manager()
    {
        var claim = new ExpenseClaim { EmployeeId = Worker.Id, Status = ExpenseStatus.Submitted };
        Assert.True(ApprovalRules.CanDecideExpense(Manager, Worker, claim));
        Assert.False(ApprovalRules.CanDecideExpense(Finance, Worker, claim));
    }

    [Fact]
    public void Second_step_needs_finance_and_four_eyes()
    {
        var financeWorker = new Employee { Role = Role.Finance, ManagerId = Finance.Id };
        var claim = new ExpenseClaim { EmployeeId = financeWorker.Id, Status = ExpenseStatus.AwaitingFinance, ManagerApprovedById = Finance.Id };

        Assert.False(ApprovalRules.CanDecideExpense(Finance, financeWorker, claim)); // gave the first approval
        Assert.False(ApprovalRules.CanDecideExpense(financeWorker, financeWorker, claim)); // own claim
        Assert.True(ApprovalRules.CanDecideExpense(Finance2, financeWorker, claim));
        Assert.False(ApprovalRules.CanDecideExpense(Manager, financeWorker, claim));
    }

    [Theory]
    [InlineData(ExpenseStatus.Approved)]
    [InlineData(ExpenseStatus.Reimbursed)]
    [InlineData(ExpenseStatus.Rejected)]
    [InlineData(ExpenseStatus.Cancelled)]
    public void Closed_claims_cannot_be_decided(ExpenseStatus status)
    {
        var claim = new ExpenseClaim { EmployeeId = Worker.Id, Status = status };
        Assert.False(ApprovalRules.CanDecideExpense(Manager, Worker, claim));
        Assert.False(ApprovalRules.CanDecideExpense(Admin, Worker, claim));
    }

    [Fact]
    public void Only_finance_pays_and_never_their_own_claim()
    {
        var claim = new ExpenseClaim { EmployeeId = Worker.Id, Status = ExpenseStatus.Approved };
        Assert.True(ApprovalRules.CanReimburse(Finance, claim));
        Assert.False(ApprovalRules.CanReimburse(Manager, claim));

        var own = new ExpenseClaim { EmployeeId = Finance.Id, Status = ExpenseStatus.Approved };
        Assert.False(ApprovalRules.CanReimburse(Finance, own));

        var notYet = new ExpenseClaim { EmployeeId = Worker.Id, Status = ExpenseStatus.AwaitingFinance };
        Assert.False(ApprovalRules.CanReimburse(Finance, notYet));
    }

    [Fact]
    public void Colleagues_see_away_not_the_reason()
    {
        Assert.False(ApprovalRules.CanSeeLeaveDetails(Colleague, Worker));
        Assert.False(ApprovalRules.CanSeeLeaveDetails(Finance, Worker));
        Assert.True(ApprovalRules.CanSeeLeaveDetails(Manager, Worker));
        Assert.True(ApprovalRules.CanSeeLeaveDetails(Admin, Worker));
        Assert.True(ApprovalRules.CanSeeLeaveDetails(Worker, Worker));
    }

    [Fact]
    public void Claims_are_visible_to_claimant_manager_finance_and_hr_only()
    {
        Assert.True(ApprovalRules.CanViewExpense(Worker, Worker));
        Assert.True(ApprovalRules.CanViewExpense(Manager, Worker));
        Assert.True(ApprovalRules.CanViewExpense(Finance, Worker));
        Assert.True(ApprovalRules.CanViewExpense(Admin, Worker));
        Assert.False(ApprovalRules.CanViewExpense(Colleague, Worker));
        Assert.False(ApprovalRules.CanViewExpense(OtherManager, Worker));
    }
}
