import { canApprove, menuFor } from './nav';

describe('menuFor', () => {
  const labels = (role: Parameters<typeof menuFor>[0]) => menuFor(role).map((i) => i.label);

  it('gives employees their own pages only', () => {
    expect(labels('Employee')).toEqual(['My leave', 'My expenses', 'Team calendar']);
    expect(canApprove('Employee')).toBe(false);
  });

  it('adds approvals and the dashboard for managers and finance', () => {
    expect(labels('Manager')).toContain('Approvals');
    expect(labels('Finance')).toContain('Dashboard');
    expect(labels('Manager')).not.toContain('Emails sent');
  });

  it('adds the email log for HR', () => {
    expect(labels('Admin')).toContain('Emails sent');
    expect(canApprove('Admin')).toBe(true);
  });
});
