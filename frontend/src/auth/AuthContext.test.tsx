// @vitest-environment jsdom
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { auth } from '../api';
import { HEARTBEAT_MS } from './activity';
import { AuthProvider } from './AuthContext';

vi.mock('../api', () => ({ refreshCsrf: vi.fn(async () => 'x'), auth: { me: vi.fn(), keepAlive: vi.fn(async () => ({})) } }));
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
