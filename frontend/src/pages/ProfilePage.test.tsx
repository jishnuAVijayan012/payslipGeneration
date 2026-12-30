import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import ProfilePage from './ProfilePage';

const auth = vi.hoisted(() => ({ user: {} as Record<string, unknown> }));
vi.mock('../api', () => ({ profile: { update: vi.fn(), uploadSignature: vi.fn(), signatureUrl: () => '' } }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: auth.user, setUser: vi.fn(), changePassword: vi.fn() }) }));

const show = (role: string) => {
  auth.user = { id: 1, fullName: 'Meera Nair', email: 'meera@x.com', designation: 'HR Manager', role, employeeCode: 'E1', hasSignature: false };
  render(<ProfilePage />);
};
const field = (label: string) => screen.getByLabelText(label) as HTMLInputElement;

describe('ProfilePage details', () => {
  it.each(['HR', 'Accountant'])('are read-only for %s', (role) => {
    show(role);
    expect(screen.queryByRole('button', { name: 'Edit profile' })).toBeNull();
    for (const label of ['Full name', 'Employee code', 'Email', 'Designation']) expect(field(label).readOnly).toBe(true);
  });

  it('can be edited by the administrator', () => {
    show('Admin');
    expect(screen.queryByRole('button', { name: 'Edit profile' })).not.toBeNull();
  });
});
