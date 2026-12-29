import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { users } from '../api';
import UsersPage from './UsersPage';

const person = (id: number, fullName: string, passwordCreated: boolean) =>
  ({ id, fullName, email: `u${id}@x.com`, designation: 'Clerk', role: 'HR', isActive: true, mustChangePassword: false, passwordCreated });

vi.mock('../api', () => ({ users: { list: vi.fn(), resendWelcome: vi.fn(async () => ({ sent: true })) } }));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ user: { id: 99 } }) }));

const resend = (name: string) => screen.queryByRole('button', { name: `Resend welcome email to ${name}` });

describe('UsersPage Resend welcome email', () => {
  it('is offered only to people who have not created a password, and stays after sending', async () => {
    vi.mocked(users.list).mockResolvedValue([person(1, 'Pending Person', false), person(2, 'Ready Person', true)] as never);
    render(<MemoryRouter><UsersPage /></MemoryRouter>);
    await screen.findByText('Pending Person');
    expect(resend('Ready Person')).toBeNull();

    await userEvent.click(resend('Pending Person')!);
    await screen.findByText('Welcome email sent to u1@x.com.');
    expect(users.resendWelcome).toHaveBeenCalledWith(1);
    expect(resend('Pending Person')).not.toBeNull();
  });
});
