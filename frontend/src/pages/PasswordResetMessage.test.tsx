import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { auth } from '../api';
import { AuthProvider } from '../auth/AuthContext';
import ForgotPage from './ForgotPage';
import LoginPage from './LoginPage';
import SetPasswordPage from './SetPasswordPage';

vi.mock('../api', () => ({
  refreshCsrf: vi.fn(async () => 'x'),
  auth: {
    me: vi.fn(async () => { throw new Error('Not signed in.'); }),
    keepAlive: vi.fn(),
    forgot: vi.fn(async () => ({ message: 'If the email is registered, an OTP has been sent.' })),
    verifyOtp: vi.fn(async () => ({ resetToken: 't' })),
    reset: vi.fn(async () => undefined),
  },
}));

const open = (path: string) =>
  render(
    <AuthProvider>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/forgot" element={<ForgotPage />} />
          <Route path="/set-password" element={<SetPasswordPage />} />
          <Route path="/login" element={<LoginPage />} />
        </Routes>
      </MemoryRouter>
    </AuthProvider>,
  );

const choosePassword = async (button: string) => {
  await userEvent.type(screen.getByLabelText('New password'), 'New#12345');
  await userEvent.type(screen.getByLabelText('Confirm new password'), 'New#12345');
  await userEvent.click(screen.getByRole('button', { name: button }));
};

describe('success message after setting a password', () => {
  it('is shown on the login page after Forgot password', async () => {
    open('/forgot');
    await userEvent.type(screen.getByRole('textbox'), 'a@x.com');
    await userEvent.click(screen.getByRole('button', { name: 'Send OTP' }));
    await userEvent.type(await screen.findByLabelText('OTP digit 1'), '1');
    for (let i = 2; i <= 6; i++) await userEvent.type(screen.getByLabelText(`OTP digit ${i}`), '1');
    await userEvent.click(screen.getByRole('button', { name: 'Verify' }));
    await screen.findByLabelText('New password');
    await choosePassword('Save');
    expect(await screen.findByText('Password reset successfully. Log in with your new password.')).toBeTruthy();
  }, 20_000);   // types through three steps; over 5 s on a busy machine

  it('is shown on the login page after Create your password', async () => {
    open('/set-password?email=a@x.com&token=t');
    await choosePassword('Save password');
    expect(await screen.findByText('Password created successfully. Log in with your new password.')).toBeTruthy();
  });

  it('is not shown when saving fails', async () => {
    vi.mocked(auth.reset).mockRejectedValueOnce(new Error('The reset session expired. Start again.'));
    open('/set-password?email=a@x.com&token=old');
    await choosePassword('Save password');
    expect(await screen.findByText('The reset session expired. Start again.')).toBeTruthy();
    expect(screen.queryByText(/successfully/i)).toBeNull();
    expect(screen.getByRole('button', { name: 'Save password' })).toBeTruthy();
  });
});
