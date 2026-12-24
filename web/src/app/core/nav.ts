import { Role } from './models';

export interface NavItem {
  label: string;
  icon: string;
  link: string;
  /** Shows the approval count next to the label. */
  badge?: 'approvals';
}

/** The menu by role: everyone has their own leave and expenses; approvers, finance and HR get more. */
export function menuFor(role: Role): NavItem[] {
  const items: NavItem[] = [
    { label: 'My leave', icon: 'pi pi-calendar', link: '/leave' },
    { label: 'My expenses', icon: 'pi pi-wallet', link: '/expenses' },
    { label: 'Team calendar', icon: 'pi pi-users', link: '/calendar' },
  ];
  if (role !== 'Employee') {
    items.push({
      label: 'Approvals',
      icon: 'pi pi-check-square',
      link: '/approvals',
      badge: 'approvals',
    });
    items.push({ label: 'Dashboard', icon: 'pi pi-chart-bar', link: '/dashboard' });
  }
  if (role === 'Admin') {
    items.push({ label: 'Emails sent', icon: 'pi pi-envelope', link: '/emails' });
  }
  return items;
}

export function canApprove(role: Role | undefined): boolean {
  return role === 'Manager' || role === 'Finance' || role === 'Admin';
}
