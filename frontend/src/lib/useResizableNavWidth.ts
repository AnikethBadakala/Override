import { useCallback, useEffect, useState, type KeyboardEvent as ReactKeyboardEvent, type PointerEvent as ReactPointerEvent } from 'react';

export interface UseResizableNavWidthOptions {
  storageKey: string;
  defaultWidth?: number;
  minWidth?: number;
  maxWidth?: number;
  maxViewportRatio?: number;
}

export function clampNavWidth(
  width: number,
  minWidth = 260,
  maxWidth = 560,
  maxViewportRatio = 0.5,
): number {
  const viewportCap =
    typeof window !== 'undefined'
      ? Math.max(minWidth, Math.floor(window.innerWidth * maxViewportRatio))
      : maxWidth;
  return Math.min(Math.min(maxWidth, viewportCap), Math.max(minWidth, Math.round(width)));
}

export function useResizableNavWidth({
  storageKey,
  defaultWidth = 340,
  minWidth = 260,
  maxWidth = 560,
  maxViewportRatio = 0.5,
}: UseResizableNavWidthOptions) {
  const [navWidth, setNavWidth] = useState<number>(() => {
    try {
      const raw = localStorage.getItem(storageKey);
      if (raw) {
        const parsed = Number(raw);
        if (Number.isFinite(parsed) && parsed > 0) {
          return clampNavWidth(parsed, minWidth, maxWidth, maxViewportRatio);
        }
      }
    } catch {
      // Ignore storage errors
    }
    return clampNavWidth(defaultWidth, minWidth, maxWidth, maxViewportRatio);
  });

  const [isResizing, setIsResizing] = useState(false);

  useEffect(() => {
    try {
      localStorage.setItem(storageKey, String(navWidth));
    } catch {
      // Ignore storage errors
    }
  }, [storageKey, navWidth]);

  useEffect(() => {
    const handleResize = () => {
      setNavWidth((prev) => clampNavWidth(prev, minWidth, maxWidth, maxViewportRatio));
    };
    window.addEventListener('resize', handleResize);
    return () => window.removeEventListener('resize', handleResize);
  }, [minWidth, maxWidth, maxViewportRatio]);

  const handleResizerPointerDown = useCallback((e: ReactPointerEvent<HTMLDivElement>) => {
    e.preventDefault();
    const startX = e.clientX;
    const startWidth = navWidth;
    setIsResizing(true);

    const onMove = (moveEvent: PointerEvent) => {
      const delta = moveEvent.clientX - startX;
      setNavWidth(clampNavWidth(startWidth + delta, minWidth, maxWidth, maxViewportRatio));
    };

    const onUp = () => {
      setIsResizing(false);
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);
    };

    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  }, [navWidth, minWidth, maxWidth, maxViewportRatio]);

  const handleResizerKeyDown = useCallback((e: ReactKeyboardEvent<HTMLDivElement>) => {
    const step = e.shiftKey ? 48 : 24;
    if (e.key === 'ArrowRight') {
      e.preventDefault();
      setNavWidth((prev) => clampNavWidth(prev + step, minWidth, maxWidth, maxViewportRatio));
    } else if (e.key === 'ArrowLeft') {
      e.preventDefault();
      setNavWidth((prev) => clampNavWidth(prev - step, minWidth, maxWidth, maxViewportRatio));
    } else if (e.key === 'Home') {
      e.preventDefault();
      setNavWidth(minWidth);
    } else if (e.key === 'End') {
      e.preventDefault();
      setNavWidth(clampNavWidth(maxWidth, minWidth, maxWidth, maxViewportRatio));
    }
  }, [minWidth, maxWidth, maxViewportRatio]);

  const resetWidth = useCallback(() => {
    setNavWidth(clampNavWidth(defaultWidth, minWidth, maxWidth, maxViewportRatio));
  }, [defaultWidth, minWidth, maxWidth, maxViewportRatio]);

  return {
    navWidth,
    minWidth,
    maxWidth,
    isResizing,
    handleResizerPointerDown,
    handleResizerKeyDown,
    resetWidth,
  };
}
