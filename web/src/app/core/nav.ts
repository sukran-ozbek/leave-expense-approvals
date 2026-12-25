import { Role } from './models';

export interface NavItem {
  label: string;
  /** Material Symbols name. */
  icon: string;
  link: string;
  /** Shows the approval count next to the label. */
  badge?: 'approvals';
}

/** The menu by role: everyone has their own leave and expenses; approvers, finance and HR get more. */
export function menuFor(role: Role): NavItem[] {
  const items: NavItem[] = [
    { label: 'My leave', icon: 'event', link: '/leave' },
    { label: 'My expenses', icon: 'receipt_long', link: '/expenses' },
    { label: 'Team calendar', icon: 'groups', link: '/calendar' },
  ];
  if (role !== 'Employee') {
    items.push({
      label: 'Approvals',
      icon: 'fact_check',
      link: '/approvals',
      badge: 'approvals',
    });
    items.push({ label: 'Dashboard', icon: 'bar_chart', link: '/dashboard' });
  }
  if (role === 'Admin') {
    items.push({ label: 'Emails sent', icon: 'mail', link: '/emails' });
  }
  return items;
}

export function canApprove(role: Role | undefined): boolean {
  return role === 'Manager' || role === 'Finance' || role === 'Admin';
}
