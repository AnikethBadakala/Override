import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import {
  Bookmark,
  BookMarked,
  BookOpen,
  ClipboardCheck,
  Code2,
  Flame,
  FolderGit2,
  GraduationCap,
  LayoutDashboard,
  LogOut,
  Menu,
  Moon,
  PanelLeftClose,
  PanelLeftOpen,
  ShieldCheck,
  Sun,
  UserRound,
  Wifi,
  WifiOff,
  X,
} from 'lucide-react';
import { fetchHealth, fetchLearningDashboard } from '../lib/api';
import { useAppRefresh } from '../lib/appRefresh';
import { useAuth } from '../lib/auth';
import { useTheme } from '../lib/theme';
import { AnimeEyeLogo } from './shell/AnimeEyeLogo';
import './shell/shell.css';

type ApiHealthStatus = 'checking' | 'online' | 'offline';

const NAV_ITEMS = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, end: true, adminOnly: false },
  { to: '/library', label: 'Library', icon: BookOpen, end: false, adminOnly: false },
  { to: '/workspace', label: 'Learning Workspace', icon: Code2, end: false, adminOnly: false },
  { to: '/references', label: 'Reference Library', icon: BookMarked, end: false, adminOnly: false },
  { to: '/projects', label: 'AI Project Lab', icon: FolderGit2, end: false, adminOnly: false },
  { to: '/assessments', label: 'Assessments', icon: ClipboardCheck, end: false, adminOnly: false },
  { to: '/bookmarks', label: 'Bookmarks', icon: Bookmark, end: false, adminOnly: false },
  { to: '/my-learning', label: 'My Learning', icon: GraduationCap, end: false, adminOnly: false },
  { to: '/admin', label: 'Admin', icon: ShieldCheck, end: false, adminOnly: true },
] as const;

export function AppShell({ children }: { children: ReactNode }) {
  const { theme, toggleTheme } = useTheme();
  const { appUser, isAdmin, logout } = useAuth();
  const { isRefreshing, triggerRefresh, registerRefreshTask } = useAppRefresh();
  const logoRef = useRef<HTMLImageElement>(null);
  const navigate = useNavigate();
  const [collapsed, setCollapsed] = useState(false);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [apiStatus, setApiStatus] = useState<ApiHealthStatus>('checking');
  const [streakDays, setStreakDays] = useState<number | null>(null);

  const checkApi = useCallback(async (signal?: AbortSignal) => {
    setApiStatus('checking');
    try {
      await fetchHealth(signal);
      setApiStatus('online');
    } catch {
      if (!signal?.aborted) setApiStatus('offline');
    }
  }, []);

  const refreshStreak = useCallback(async (signal?: AbortSignal) => {
    if (!appUser) {
      setStreakDays(null);
      return;
    }
    try {
      const d = await fetchLearningDashboard(signal);
      setStreakDays(d.currentStreak);
    } catch {
      if (!signal?.aborted) setStreakDays(null);
    }
  }, [appUser]);

  useEffect(() => {
    const controller = new AbortController();
    void checkApi(controller.signal);
    return () => controller.abort();
  }, [checkApi]);

  useEffect(() => {
    const controller = new AbortController();
    void refreshStreak(controller.signal);
    return () => controller.abort();
  }, [refreshStreak]);

  useEffect(() => {
    return registerRefreshTask('shell-status', async () => {
      await Promise.all([checkApi(), refreshStreak()]);
    });
  }, [registerRefreshTask, checkApi, refreshStreak]);

  const handleLogoRefresh = () => {
    const rect = logoRef.current?.getBoundingClientRect() ?? null;
    void triggerRefresh(rect);
  };

  const handleLogout = async () => {
    await logout();
    navigate('/login', { replace: true });
  };

  const isDark = theme === 'dark';
  const visibleNavItems = NAV_ITEMS.filter((item) => !item.adminOnly || isAdmin);
  const displayName = appUser?.displayName || 'Learner';
  const roleLabel = appUser?.role ?? 'Learner';

  return (
    <div className="app-shell">
      <header className="topbar">
        <div className="topbar-left">
          <button
            type="button"
            className="shell-icon-btn mobile-only"
            onClick={() => setMobileOpen(true)}
            aria-label="Open navigation menu"
          >
            <Menu size={20} />
          </button>

          <button
            type="button"
            className="shell-icon-btn desktop-only"
            onClick={() => setCollapsed((prev) => !prev)}
            aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
            title={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
          >
            {collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
          </button>

          <div className="brand-mark">
            <button
              type="button"
              className="brand-refresh-btn"
              onClick={handleLogoRefresh}
              disabled={isRefreshing}
              aria-label="Refresh application"
              title="Refresh application"
            >
              <AnimeEyeLogo imgRef={logoRef} size="header" />
            </button>
            <div className="brand-copy">
              <span className="brand-name">OVERRIDE</span>
              <span className="brand-tagline">Surpass Your Limits.</span>
            </div>
          </div>
        </div>

        <div className="topbar-right">
          <div className="streak-pill" title="Current consecutive learning streak">
            <Flame size={15} />
            <span>{streakDays !== null ? `${streakDays}d streak` : '— streak'}</span>
          </div>

          <button
            type="button"
            className={`api-pill api-${apiStatus}`}
            onClick={() => void checkApi()}
            title={
              apiStatus === 'online'
                ? 'Backend health check passed (/api/health). Click to re-check.'
                : apiStatus === 'offline'
                  ? 'Backend API offline or waking up. Click to retry.'
                  : 'Checking backend API status...'
            }
            aria-label={`API status: ${apiStatus}. Click to retry health check.`}
          >
            {apiStatus === 'offline' ? <WifiOff size={14} /> : <Wifi size={14} />}
            <span className="api-pill-label">
              {apiStatus === 'online'
                ? 'API Online'
                : apiStatus === 'offline'
                  ? 'API Offline'
                  : 'Checking API'}
            </span>
          </button>

          <button
            type="button"
            className="shell-icon-btn"
            onClick={toggleTheme}
            aria-label={isDark ? 'Switch to light theme' : 'Switch to dark theme'}
            title={isDark ? 'Switch to light theme' : 'Switch to dark theme'}
          >
            {isDark ? <Sun size={18} /> : <Moon size={18} />}
          </button>

          <div className="topbar-user" title={`${displayName} (${roleLabel})`}>
            <UserRound size={15} className="topbar-user-icon" aria-hidden="true" />
            <div className="topbar-user-copy">
              <span className="topbar-user-name">{displayName}</span>
              <span className="topbar-user-role">{roleLabel}</span>
            </div>
          </div>

          <button
            type="button"
            className="shell-icon-btn"
            onClick={() => void handleLogout()}
            aria-label="Sign out"
            title="Sign out"
          >
            <LogOut size={18} />
          </button>
        </div>
      </header>

      <div className="app-body">
        {mobileOpen ? (
          <div
            className="sidebar-backdrop"
            onClick={() => setMobileOpen(false)}
            aria-hidden="true"
          />
        ) : null}

        <aside
          className={`sidebar ${collapsed ? 'collapsed' : ''} ${mobileOpen ? 'mobile-open' : ''}`}
          aria-label="Primary navigation"
        >
          <div className="sidebar-mobile-header">
            <span className="brand-name">OVERRIDE</span>
            <button
              type="button"
              className="shell-icon-btn"
              onClick={() => setMobileOpen(false)}
              aria-label="Close navigation menu"
            >
              <X size={18} />
            </button>
          </div>

          <nav className="sidebar-nav">
            {visibleNavItems.map(({ to, label, icon: Icon, end }) => (
              <NavLink
                key={to}
                to={to}
                end={end}
                onClick={() => setMobileOpen(false)}
                title={collapsed ? label : undefined}
                className={({ isActive }) => `sidebar-link ${isActive ? 'active' : ''}`}
              >
                <Icon size={19} className="sidebar-link-icon" aria-hidden="true" />
                <span className="sidebar-link-label">{label}</span>
              </NavLink>
            ))}
          </nav>

          <div className="sidebar-footer">
            <div className="sidebar-note">
              <span className="sidebar-note-title">Stay hungry.</span>
              <span className="sidebar-note-sub">Stay disciplined. Stay obsessed.</span>
            </div>
          </div>
        </aside>

        <main className="main-canvas" id="main-content">
          <div className="main-inner">{children}</div>
        </main>
      </div>
    </div>
  );
}
