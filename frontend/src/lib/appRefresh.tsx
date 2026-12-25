import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { createPortal } from 'react-dom';
import { useAuth } from './auth';
import { FlameCanvas } from '../components/shell/FlameCanvas';
import '../components/shell/refresh-overlay.css';

type RefreshTask = () => Promise<void>;
type UnsavedGuard = () => string | null;

type OverlayPhase = 'idle' | 'entering' | 'centered' | 'fading' | 'error';

interface AppRefreshContextValue {
  isRefreshing: boolean;
  refreshEpoch: number;
  triggerRefresh: (originRect?: DOMRect | null) => Promise<void>;
  registerRefreshTask: (id: string, task: RefreshTask) => () => void;
  registerUnsavedGuard: (id: string, guard: UnsavedGuard) => () => void;
}

const AppRefreshContext = createContext<AppRefreshContextValue | null>(null);

const MIN_ANIMATION_MS = 1600;
const FADE_OUT_MS = 270;

function computeStartTransform(originRect: DOMRect | null): string {
  if (!originRect || typeof window === 'undefined') {
    return 'translate3d(0px, 0px, 0px) scale(0.32)';
  }
  const viewportCenterX = window.innerWidth / 2;
  const viewportCenterY = window.innerHeight / 2;
  const originCenterX = originRect.left + originRect.width / 2;
  const originCenterY = originRect.top + originRect.height / 2;
  const targetSize = window.innerWidth <= 640 ? 110 : 140;
  const scale = Math.max(0.2, Math.min(1, originRect.width / targetSize));
  const dx = originCenterX - viewportCenterX;
  const dy = originCenterY - viewportCenterY;
  return `translate3d(${dx}px, ${dy}px, 0px) scale(${scale})`;
}

export function AppRefreshProvider({ children }: { children: ReactNode }) {
  const { refreshUser } = useAuth();
  const [phase, setPhase] = useState<OverlayPhase>('idle');
  const [refreshEpoch, setRefreshEpoch] = useState(0);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [startTransform, setStartTransform] = useState<string>('translate3d(0px, 0px, 0px) scale(0.32)');
  const [isMovedToCenter, setIsMovedToCenter] = useState(false);

  const tasksRef = useRef<Map<string, RefreshTask>>(new Map());
  const guardsRef = useRef<Map<string, UnsavedGuard>>(new Map());
  const inFlightRef = useRef(false);
  const timersRef = useRef<number[]>([]);

  const clearTimers = useCallback(() => {
    timersRef.current.forEach((id) => window.clearTimeout(id));
    timersRef.current = [];
  }, []);

  useEffect(() => {
    return () => clearTimers();
  }, [clearTimers]);

  const registerRefreshTask = useCallback((id: string, task: RefreshTask) => {
    tasksRef.current.set(id, task);
    return () => {
      tasksRef.current.delete(id);
    };
  }, []);

  const registerUnsavedGuard = useCallback((id: string, guard: UnsavedGuard) => {
    guardsRef.current.set(id, guard);
    return () => {
      guardsRef.current.delete(id);
    };
  }, []);

  const runRefreshWork = useCallback(async () => {
    const startTime = Date.now();
    const minWait = new Promise<void>((resolve) => {
      const id = window.setTimeout(resolve, MIN_ANIMATION_MS);
      timersRef.current.push(id);
    });

    const work = (async () => {
      await refreshUser();
      const tasks = Array.from(tasksRef.current.values());
      const results = await Promise.allSettled(tasks.map((fn) => fn()));
      const rejected = results.find((r): r is PromiseRejectedResult => r.status === 'rejected');
      if (rejected) {
        throw rejected.reason instanceof Error
          ? rejected.reason
          : new Error('One or more refresh requests failed.');
      }
      // Increment refresh epoch so active route components refetch cleanly while preserving URL & state.
      setRefreshEpoch((prev) => prev + 1);
    })();

    await Promise.all([work, minWait]);
    const elapsed = Date.now() - startTime;
    if (elapsed < MIN_ANIMATION_MS) {
      await new Promise((r) => window.setTimeout(r, MIN_ANIMATION_MS - elapsed));
    }
  }, [refreshUser]);

  const triggerRefresh = useCallback(
    async (originRect?: DOMRect | null) => {
      if (inFlightRef.current) return;

      // Protect unsaved user input before refreshing
      for (const guard of guardsRef.current.values()) {
        const message = guard();
        if (message) {
          const proceed = window.confirm(message);
          if (!proceed) return;
          break;
        }
      }

      inFlightRef.current = true;
      clearTimers();
      setErrorMessage(null);

      const prefersReducedMotion =
        typeof window !== 'undefined' &&
        window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;

      setStartTransform(computeStartTransform(originRect ?? null));
      setIsMovedToCenter(Boolean(prefersReducedMotion));
      setPhase('entering');

      // Kick off smooth movement from header logo position to center on next frame
      const frameTimer = window.setTimeout(() => {
        setIsMovedToCenter(true);
        setPhase('centered');
      }, 24);
      timersRef.current.push(frameTimer);

      try {
        await runRefreshWork();
        setPhase('fading');
        const hideTimer = window.setTimeout(() => {
          setPhase('idle');
          setIsMovedToCenter(false);
          inFlightRef.current = false;
        }, FADE_OUT_MS);
        timersRef.current.push(hideTimer);
      } catch (err) {
        setErrorMessage(
          err instanceof Error ? err.message : 'Unable to refresh application data right now.',
        );
        setPhase('error');
        inFlightRef.current = false;
      }
    },
    [clearTimers, runRefreshWork],
  );

  const handleDismissError = useCallback(() => {
    clearTimers();
    setPhase('idle');
    setErrorMessage(null);
    setIsMovedToCenter(false);
    inFlightRef.current = false;
  }, [clearTimers]);

  const handleRetry = useCallback(() => {
    setErrorMessage(null);
    void triggerRefresh(null);
  }, [triggerRefresh]);

  const isRefreshing = phase === 'entering' || phase === 'centered';

  const value = useMemo<AppRefreshContextValue>(
    () => ({
      isRefreshing,
      refreshEpoch,
      triggerRefresh,
      registerRefreshTask,
      registerUnsavedGuard,
    }),
    [isRefreshing, refreshEpoch, triggerRefresh, registerRefreshTask, registerUnsavedGuard],
  );

  const overlay =
    phase !== 'idle' && typeof document !== 'undefined'
      ? createPortal(
          <div
            className={`refresh-overlay ${phase === 'fading' ? 'is-fading' : 'is-visible'}`}
            role="status"
            aria-live="polite"
            aria-busy={isRefreshing}
          >
            <FlameCanvas active={phase === 'entering' || phase === 'centered' || phase === 'fading'} />
            <div className="refresh-stage">
              <div
                className="refresh-logo-traveler"
                style={{
                  transform: isMovedToCenter ? 'translate3d(0px, 0px, 0px) scale(1)' : startTransform,
                }}
              >
                <img
                  src="/logo.png"
                  alt=""
                  className={`refresh-logo-img ${isRefreshing ? 'is-spinning' : ''}`}
                  width={140}
                  height={140}
                />
              </div>

              <div className={`refresh-copy ${phase === 'centered' || phase === 'error' ? 'is-visible' : ''}`}>
                <span className="refresh-brand-title">OVERRIDE</span>
                {phase === 'error' ? null : (
                  <span className="refresh-status-text">Refreshing...</span>
                )}
              </div>

              {phase === 'error' && errorMessage ? (
                <div className="refresh-error-card" role="alert">
                  <p className="refresh-error-text">{errorMessage}</p>
                  <div className="refresh-error-actions">
                    <button type="button" className="btn btn-primary btn-sm" onClick={handleRetry}>
                      Retry
                    </button>
                    <button type="button" className="btn btn-secondary btn-sm" onClick={handleDismissError}>
                      Close
                    </button>
                  </div>
                </div>
              ) : null}
            </div>
          </div>,
          document.body,
        )
      : null;

  return (
    <AppRefreshContext.Provider value={value}>
      {children}
      {overlay}
    </AppRefreshContext.Provider>
  );
}

export function useAppRefresh(): AppRefreshContextValue {
  const ctx = useContext(AppRefreshContext);
  if (!ctx) {
    throw new Error('useAppRefresh must be used inside AppRefreshProvider');
  }
  return ctx;
}
