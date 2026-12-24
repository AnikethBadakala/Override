import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from 'react';
import {
  ApiError,
  fetchCurrentUser,
  loginWithAccessId,
  logoutSession,
} from './api';
import { setStorageUserScope } from './storage';
import type { CurrentUser } from '../types';

export interface AuthResult {
  error: string | null;
}

interface AuthContextValue {
  loading: boolean;
  appUser: CurrentUser | null;
  isAdmin: boolean;
  authError: string | null;
  login: (accessId: string) => Promise<AuthResult>;
  logout: () => Promise<void>;
  refreshUser: () => Promise<void>;
  clearAuthError: () => void;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [loading, setLoading] = useState(true);
  const [appUser, setAppUser] = useState<CurrentUser | null>(null);
  const [authError, setAuthError] = useState<string | null>(null);

  const loadCurrentUser = useCallback(async (signal?: AbortSignal) => {
    try {
      const current = await fetchCurrentUser(signal);
      setAppUser(current);
      setStorageUserScope(current.userId);
      setAuthError(null);
    } catch (err) {
      if (signal?.aborted) return;
      setAppUser(null);
      setStorageUserScope(null);
      if (err instanceof ApiError && err.status === 401) {
        setAuthError(null);
      } else {
        setAuthError(
          err instanceof Error
            ? err.message
            : 'Unable to reach the OVERRIDE API.',
        );
      }
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadCurrentUser(controller.signal).finally(() => {
      if (!controller.signal.aborted) {
        setLoading(false);
      }
    });
    return () => controller.abort();
  }, [loadCurrentUser]);

  const login = useCallback(async (accessId: string): Promise<AuthResult> => {
    setAuthError(null);
    try {
      const current = await loginWithAccessId(accessId.trim());
      setAppUser(current);
      setStorageUserScope(current.userId);
      return { error: null };
    } catch (err) {
      const message =
        err instanceof Error ? err.message : 'Unable to sign in. Please try again.';
      return { error: message };
    }
  }, []);

  const logout = useCallback(async () => {
    try {
      await logoutSession();
    } catch {
      // Clear local auth state even if network fails during sign out.
    } finally {
      setAppUser(null);
      setStorageUserScope(null);
      setAuthError(null);
    }
  }, []);

  const refreshUser = useCallback(async () => {
    await loadCurrentUser();
  }, [loadCurrentUser]);

  const clearAuthError = useCallback(() => setAuthError(null), []);

  const value = useMemo<AuthContextValue>(
    () => ({
      loading,
      appUser,
      isAdmin: appUser?.role === 'Admin',
      authError,
      login,
      logout,
      refreshUser,
      clearAuthError,
    }),
    [loading, appUser, authError, login, logout, refreshUser, clearAuthError],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAuth must be used inside AuthProvider');
  }
  return ctx;
}
