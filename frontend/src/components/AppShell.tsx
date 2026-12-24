import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { NavLink } from 'react-router-dom';
import {
  BookOpen,
  Code2,
  Flame,
  GraduationCap,
  LayoutDashboard,
  Menu,
  Moon,
  PanelLeftClose,
  PanelLeftOpen,
  ShieldCheck,
  Sun,
  Wifi,
  WifiOff,
  X,
} from 'lucide-react';
import { fetchHealth } from '../lib/api';
import { useTheme } from '../lib/theme';
import { MOCK_USER_STATS } from '../data/mockDashboard';
import './shell/shell.css';

type ApiHealthStatus = 'checking' | 'online' | 'offline';

const NAV_ITEMS = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, end: true },
  { to: '/library', label: 'Library', icon: BookOpen, end: false },
  { to: '/workspace', label: 'Learning Workspace', icon: Code2, end: false },
  { to: '/my-learning', label: 'My Learning', icon: GraduationCap, end: false },
  { to: '/admin', label: 'Admin', icon: ShieldCheck, end: false },
] as const;

export function AppShell({ children }: { children: ReactNode }) {
  const { theme, toggleTheme } = useTheme();
  const [collapsed, setCollapsed] = useState(false);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [apiStatus, setApiStatus] = useState<ApiHealthStatus>('checking');

  const checkApi = useCallback(async (signal?: AbortSignal) => {
    setApiStatus('checking');
    try {
      await fetchHealth(signal);
      setApiStatus('online');
    } catch {
      if (!signal?.aborted) setApiStatus('offline');
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void checkApi(controller.signal);
    return () => controller.abort();
  }, [checkApi]);

  const isDark = theme === 'dark';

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
            <img src="/favicon.svg" alt="" width={34} height={34} aria-hidden="true" />
            <div className="brand-copy">
              <span className="brand-name">OVERRIDE</span>
              <span className="brand-tagline">Surpass Your Limits.</span>
            </div>
          </div>
        </div>

        <div className="topbar-right">
          <div className="streak-pill" title="Current learning streak (mock data)">
            <Flame size={15} />
            <span>{MOCK_USER_STATS.streakDays}d streak</span>
          </div>

          <button
            type="button"
            className={`api-pill api-${apiStatus}`}
            onClick={() => void checkApi()}
            title={
              apiStatus === 'online'
                ? 'Backend health check passed (/api/health). Click to re-check.'
                : apiStatus === 'offline'
                  ? 'Backend API offline on localhost:5180. Click to retry.'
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
            {NAV_ITEMS.map(({ to, label, icon: Icon, end }) => (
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
