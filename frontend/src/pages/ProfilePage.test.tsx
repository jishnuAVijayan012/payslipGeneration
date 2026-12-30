import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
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
  it.each([
    ['HR', ['Employee code', 'Email', 'Designation']],
    ['Accountant', ['Employee code', 'Email', 'Designation']],
    ['Admin', []],
  ])('keeps the right fields read-only while %s is editing', async (role, locked) => {
    show(role);
    await userEvent.click(screen.getByRole('button', { name: 'Edit profile' }));
    for (const label of ['Full name', 'Employee code', 'Email', 'Designation']) expect(field(label).readOnly).toBe(locked.includes(label));
  });
});
