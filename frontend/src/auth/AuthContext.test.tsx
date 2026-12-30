// @vitest-environment jsdom
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { auth } from '../api';
import { HEARTBEAT_MS } from './activity';
import { AuthProvider, useAuth } from './AuthContext';

vi.mock('../api', () => ({ refreshCsrf: vi.fn(async () => 'x'), auth: { me: vi.fn(), keepAlive: vi.fn(async () => ({})), changePassword: vi.fn(async () => undefined) } }));
(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

describe('AuthProvider activity reporting', () => {
  afterEach(() => vi.useRealTimers());

  it.each([
    ['a signed-in user', { fullName: 'A' }, 1],
    ['nobody signed in', null, 0],
  ])('reports activity for %s', async (_, user, calls) => {
    vi.useFakeTimers();
    vi.mocked(auth.keepAlive).mockClear();
    vi.mocked(auth.me).mockImplementation(async () => {
      if (!user) throw new Error('Not signed in.');
      return user as never;
    });
    const root = createRoot(document.createElement('div'));
    await act(async () => root.render(<AuthProvider>app</AuthProvider>));

    window.dispatchEvent(new Event('keydown'));
    await vi.advanceTimersByTimeAsync(HEARTBEAT_MS);

    expect(auth.keepAlive).toHaveBeenCalledTimes(calls);
    await act(async () => root.unmount());
  });
});

describe('AuthProvider password change', () => {
  it('signs the user out and says why', async () => {
    vi.mocked(auth.me).mockImplementation(async () => ({ fullName: 'A' }) as never);
    let state!: ReturnType<typeof useAuth>;
    function Probe() {
      state = useAuth();
      return null;
    }
    const root = createRoot(document.createElement('div'));
    await act(async () => root.render(<AuthProvider><Probe /></AuthProvider>));
    expect(state.user).not.toBeNull();

    await act(async () => state.changePassword('Old#1234', 'New#1234'));

    expect(auth.changePassword).toHaveBeenCalledWith('Old#1234', 'New#1234');
    expect(state.user).toBeNull();
    expect(state.notice).toMatch(/password changed/i);
    await act(async () => root.unmount());
  });
});
