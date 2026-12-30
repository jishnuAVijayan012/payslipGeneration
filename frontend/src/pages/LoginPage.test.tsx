import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import LoginPage from './LoginPage';

const login = vi.hoisted(() => vi.fn(async () => ({ mustChangePassword: false })));
vi.mock('../auth/AuthContext', () => ({ useAuth: () => ({ login, notice: null, clearNotice: vi.fn() }) }));

describe('LoginPage email field', () => {
  it('takes no spaces and sends the email with the case as typed', async () => {
    render(<MemoryRouter><LoginPage /></MemoryRouter>);
    const email = screen.getByPlaceholderText('name@company.com') as HTMLInputElement;

    await userEvent.type(email, ' Meera @x.com ');
    expect(email.value).toBe('Meera@x.com');

    await userEvent.clear(email);
    await userEvent.click(email);
    await userEvent.paste('  Meera@x .com\t');
    expect(email.value).toBe('Meera@x.com');

    await userEvent.type(screen.getByPlaceholderText('••••••••••'), 'Secret#123');
    await userEvent.click(screen.getByRole('button', { name: 'Log in' }));
    expect(login).toHaveBeenCalledWith('Meera@x.com', 'Secret#123');
  });
});
