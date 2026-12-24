import { useCallback, useEffect, useState, type ReactNode } from 'react';
import { fetchHealth } from '../../lib/api';
import { MOCK_USER_STATS } from '../../data/mockDashboard';
import { Sidebar } from './Sidebar';
import { TopNavigation, type ApiHealthStatus } from './TopNavigation';
import './shell.css';

interface AppShellProps {
  children: ReactNode;
}

export function AppShell({ children }: AppShellProps) {
  const [collapsed, setCollapsed] = useState(false);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [apiStatus, setApiStatus] = useState<ApiHealthStatus>('checking');

  const checkApi = useCallback(async (signal?: AbortSignal) => {
    setApiStatus('checking');
    try {
      await fetchHealth(signal);
      setApiStatus('online');
    } catch {
      if (!signal?.aborted) {
        setApiStatus('offline');
      }
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void checkApi(controller.signal);
    return () => controller.abort();
  }, [checkApi]);

  return (
    <div className="app-shell">
      <TopNavigation
        collapsed={collapsed}
        onToggleSidebar={() => setCollapsed((prev) => !prev)}
        onOpenMobileMenu={() => setMobileOpen(true)}
        apiStatus={apiStatus}
        onRetryApi={() => void checkApi()}
        streakDays={MOCK_USER_STATS.streakDays}
      />

      <div className="app-body">
        <Sidebar
          collapsed={collapsed}
          mobileOpen={mobileOpen}
          onCloseMobile={() => setMobileOpen(false)}
        />

        <main className="main-canvas" id="main-content">
          <div className="main-inner">{children}</div>
        </main>
      </div>
    </div>
  );
}
