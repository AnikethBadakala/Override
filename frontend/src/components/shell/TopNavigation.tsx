import { Menu, PanelLeftClose, PanelLeftOpen, Flame, Wifi, WifiOff } from 'lucide-react';
import { ThemeToggle } from './ThemeToggle';

export type ApiHealthStatus = 'checking' | 'online' | 'offline';

interface TopNavigationProps {
  collapsed: boolean;
  onToggleSidebar: () => void;
  onOpenMobileMenu: () => void;
  apiStatus: ApiHealthStatus;
  onRetryApi: () => void;
  streakDays: number;
}

export function TopNavigation({
  collapsed,
  onToggleSidebar,
  onOpenMobileMenu,
  apiStatus,
  onRetryApi,
  streakDays,
}: TopNavigationProps) {
  return (
    <header className="topbar">
      <div className="topbar-left">
        <button
          type="button"
          className="shell-icon-btn mobile-only"
          onClick={onOpenMobileMenu}
          aria-label="Open navigation menu"
        >
          <Menu size={20} />
        </button>

        <button
          type="button"
          className="shell-icon-btn desktop-only"
          onClick={onToggleSidebar}
          aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
          title={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
        >
          {collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
        </button>

        <div className="brand-mark">
          <span className="brand-glyph" aria-hidden="true">
            O
          </span>
          <div className="brand-copy">
            <span className="brand-name">OVERRIDE</span>
            <span className="brand-tagline">Surpass Your Limits.</span>
          </div>
        </div>
      </div>

      <div className="topbar-right">
        <div className="streak-pill" title="Current learning streak (mock data)">
          <Flame size={15} />
          <span>{streakDays}d streak</span>
        </div>

        <button
          type="button"
          className={`api-pill api-${apiStatus}`}
          onClick={onRetryApi}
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

        <ThemeToggle />
      </div>
    </header>
  );
}
