import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { auth, refreshCsrf } from '../api';
import { onSessionExpired } from '../api/client';
import type { User } from '../api/types';
import { trackActivity } from './activity';

interface AuthState {
  user: User | null;
  loading: boolean;
  notice: string | null;
  login: (email: string, password: string) => Promise<User>;
  logout: () => Promise<void>;
  /** The server ends the session with the change, so the user goes back to the login page. */
  changePassword: (current: string, next: string) => Promise<void>;
  /** Sets a password with a reset or welcome-link token; the login page then shows the message. */
  resetPassword: (email: string, token: string, password: string, message: string) => Promise<void>;
  setUser: (u: User | null) => void;
  reload: () => Promise<void>;
  clearNotice: () => void;
}

const Ctx = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    onSessionExpired((message) => {
      setUser(null);
      setNotice(message);
    });
    let alive = true;
    (async () => {
      try {
        await refreshCsrf();
      } catch {
        /* retried on first non-GET */
      }
      try {
        const u = await auth.me();
        if (alive) setUser(u);
      } catch {
        if (alive) setUser(null);
      } finally {
        if (alive) setLoading(false);
      }
    })();
    return () => {
      alive = false;
      onSessionExpired(null);
    };
  }, []);

  const signedIn = user !== null;
  useEffect(() => {
    if (!signedIn) return;
    return trackActivity(() => {
      auth.keepAlive().catch(() => undefined);
    });
  }, [signedIn]);

  const login = useCallback(async (email: string, password: string) => {
    const u = await auth.login(email, password);
    setNotice(null);
    setUser(u);
    return u;
  }, []);

  const logout = useCallback(async () => {
    try {
      await auth.logout();
    } finally {
      setUser(null);
    }
  }, []);

  const changePassword = useCallback(async (current: string, next: string) => {
    await auth.changePassword(current, next);
    setNotice('Password changed. Log in with your new password.');
    setUser(null);
  }, []);

  const resetPassword = useCallback(async (email: string, token: string, password: string, message: string) => {
    await auth.reset(email, token, password);
    setNotice(message);
  }, []);

  const reload = useCallback(async () => {
    try {
      setUser(await auth.me());
    } catch {
      setUser(null);
    }
  }, []);

  const clearNotice = useCallback(() => setNotice(null), []);

  const value = useMemo(
    () => ({ user, loading, notice, login, logout, changePassword, resetPassword, setUser, reload, clearNotice }),
    [user, loading, notice, login, logout, changePassword, resetPassword, reload, clearNotice],
  );
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useAuth(): AuthState {
  const v = useContext(Ctx);
  if (!v) throw new Error('useAuth must be used inside AuthProvider');
  return v;
}
