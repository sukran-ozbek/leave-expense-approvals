export type Role = 'Employee' | 'Manager' | 'Finance' | 'Admin';
export type LeaveType = 'Annual' | 'Sick' | 'Unpaid';
export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
export type ExpenseStatus =
  'Submitted' | 'AwaitingFinance' | 'Approved' | 'Reimbursed' | 'Rejected' | 'Cancelled';
export type ExpenseCategory =
  'Travel' | 'Accommodation' | 'Meals' | 'Equipment' | 'Training' | 'Other';
export type Decision = 'Approve' | 'Reject';

export interface UserInfo {
  id: string;
  email: string;
  fullName: string;
  role: Role;
  jobTitle: string;
  department: string;
  managerName: string | null;
}

export interface LoginResponse {
  token: string;
  expiresAtUtc: string;
  user: UserInfo;
}

export interface LeaveBalance {
  year: number;
  entitlement: number;
  approved: number;
  pending: number;
  available: number;
}

export interface LeavePreview {
  days: number;
  holidaysInRange: string[];
  balance: LeaveBalance;
}

export interface LeaveRequest {
  id: string;
  type: LeaveType;
  startDate: string;
  endDate: string;
  halfDay: boolean;
  days: number;
  reason: string | null;
  status: LeaveStatus;
  decidedBy: string | null;
  decisionNote: string | null;
  createdAtUtc: string;
  decidedAtUtc: string | null;
  canCancel: boolean;
  version: number;
}

export interface CreateLeave {
  type: LeaveType;
  startDate: string;
  endDate: string;
  halfDay: boolean;
  reason: string | null;
}

export interface Receipt {
  id: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
}

export interface ExpenseItem {
  id: string;
  date: string;
  category: ExpenseCategory;
  amount: number;
  description: string;
  receipt: Receipt | null;
  policyWarning: string | null;
}

export interface ApprovalStep {
  action: 'Submitted' | 'Approved' | 'FinanceApproved' | 'Rejected' | 'Cancelled' | 'Reimbursed';
  actorName: string;
  note: string | null;
  atUtc: string;
}

export interface ExpenseClaim {
  id: string;
  employeeId: string;
  title: string;
  employeeName: string;
  status: ExpenseStatus;
  total: number;
  currency: string;
  needsFinanceApproval: boolean;
  hasPolicyWarnings: boolean;
  submittedAtUtc: string;
  decisionNote: string | null;
  items: ExpenseItem[];
  history: ApprovalStep[];
  canCancel: boolean;
  version: number;
}

export interface ExpenseSummary {
  id: string;
  title: string;
  status: ExpenseStatus;
  total: number;
  currency: string;
  itemCount: number;
  hasPolicyWarnings: boolean;
  submittedAtUtc: string;
}

export interface CreateExpenseItem {
  date: string;
  category: ExpenseCategory;
  amount: number;
  description: string;
  receiptId: string | null;
}

export interface ExpensePolicy {
  currency: string;
  financeApprovalThreshold: number;
  receiptRequiredAbove: number;
  categoryLimits: Record<string, number>;
  maxAgeDays: number;
}

export interface LeaveApprovalItem {
  id: string;
  employeeName: string;
  department: string;
  type: LeaveType;
  startDate: string;
  endDate: string;
  halfDay: boolean;
  days: number;
  reason: string | null;
  createdAtUtc: string;
  waitingHours: number;
  annualDaysLeftAfter: number | null;
  alsoAway: string[];
  escalated: boolean;
  version: number;
}

export interface ExpenseApprovalItem {
  id: string;
  employeeName: string;
  department: string;
  title: string;
  total: number;
  currency: string;
  status: ExpenseStatus;
  step: 'Manager' | 'Finance' | 'Payment';
  needsFinanceApproval: boolean;
  hasPolicyWarnings: boolean;
  itemCount: number;
  submittedAtUtc: string;
  waitingHours: number;
  escalated: boolean;
  version: number;
}

export interface ApprovalQueue {
  leave: LeaveApprovalItem[];
  expenses: ExpenseApprovalItem[];
  toReimburse: ExpenseApprovalItem[];
  count: number;
}

export interface CalendarEntry {
  startDate: string;
  endDate: string;
  halfDay: boolean;
  label: string;
  status: LeaveStatus;
}

export interface CalendarPerson {
  id: string;
  name: string;
  jobTitle: string;
  isMe: boolean;
  entries: CalendarEntry[];
}

export interface Holiday {
  date: string;
  name: string;
}

export interface TeamCalendar {
  month: string;
  from: string;
  to: string;
  departmentId: string;
  department: string;
  holidays: Holiday[];
  people: CalendarPerson[];
}

export interface Department {
  id: string;
  name: string;
  headcount: number;
}

export interface Kpis {
  pendingApprovals: number;
  oldestPendingHours: number | null;
  averageApprovalHours: number | null;
  medianApprovalHours: number | null;
  approvalRate: number | null;
  leaveDaysTaken: number | null;
  sickAbsenceRate: number | null;
  expenseSpend: number | null;
  expenseClaims: number | null;
  averageClaim: number | null;
  overPolicyRate: number | null;
  awaitingPayment: number | null;
}

export interface NamedAmount {
  name: string;
  amount: number;
}

export interface DashboardData {
  from: string;
  to: string;
  scope: string;
  includesLeave: boolean;
  includesExpenses: boolean;
  currency: string;
  headcount: number;
  kpis: Kpis;
  leaveByMonth: { month: string; annual: number; sick: number; unpaid: number }[];
  spendByCategory: NamedAmount[];
  spendByDepartment: NamedAmount[];
  approvalTimeByMonth: { month: string; leaveHours: number | null; expenseHours: number | null }[];
}

export interface RequestRow {
  kind: 'Leave' | 'Expense';
  id: string;
  employee: string;
  department: string;
  summary: string;
  period: string;
  days: number | null;
  amount: number | null;
  status: string;
  submittedAtUtc: string;
  decidedAtUtc: string | null;
  approvalHours: number | null;
  overPolicy: boolean;
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  pageNumber: number;
  pageSize: number;
}

export interface TableQuery {
  from: string;
  to: string;
  departmentId?: string | null;
  kind?: string | null;
  status?: string | null;
  search?: string | null;
  sort?: string | null;
  desc?: boolean;
  page?: number;
  pageSize?: number;
}

export interface EmailMessage {
  id: string;
  to: string;
  subject: string;
  body: string;
  state: 'Pending' | 'Sent' | 'LoggedOnly' | 'Failed';
  attempts: number;
  lastError: string | null;
  createdAtUtc: string;
  sentAtUtc: string | null;
}
