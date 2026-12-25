import { useEffect, useRef } from 'react';
import { sendEngagementHeartbeat } from './api';

const HEARTBEAT_INTERVAL_MS = 30_000;
const INACTIVITY_THRESHOLD_MS = 120_000;

interface TrackingParams {
  enabled: boolean;
  topicId: string | undefined;
  difficultyLevel: string;
  lessonRevision: number | undefined;
  sectionId: string;
}

/**
 * Tracks active engagement inside the Learning Workspace via authenticated 30s heartbeats.
 * - Pauses when the tab is hidden or after 120s without meaningful interaction/scroll/focus.
 * - Does NOT collect keystrokes, typed text, screen, camera, or microphone data.
 * - Server validates and caps all durations; client never reports durations.
 */
export function useEngagementTracking({
  enabled,
  topicId,
  difficultyLevel,
  lessonRevision,
  sectionId,
}: TrackingParams): void {
  const sessionIdRef = useRef<string>('');
  const seqRef = useRef<number>(0);
  const lastActivityRef = useRef<number>(Date.now());
  const paramsRef = useRef({ topicId, difficultyLevel, lessonRevision, sectionId });

  paramsRef.current = { topicId, difficultyLevel, lessonRevision, sectionId };

  useEffect(() => {
    if (!enabled || !topicId || !lessonRevision || !sectionId) {
      return;
    }

    if (!sessionIdRef.current) {
      sessionIdRef.current =
        typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
          ? crypto.randomUUID()
          : `eng-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    }

    lastActivityRef.current = Date.now();

    const markActive = () => {
      lastActivityRef.current = Date.now();
    };

    const events: (keyof WindowEventMap)[] = ['pointerdown', 'scroll', 'wheel', 'focus', 'touchstart', 'keydown'];
    // Note: keydown ONLY updates a local timestamp; no key value is ever read or sent.
    for (const ev of events) {
      window.addEventListener(ev, markActive, { passive: true });
    }

    const emitHeartbeat = () => {
      const p = paramsRef.current;
      if (!p.topicId || !p.lessonRevision || !p.sectionId) return;
      if (document.visibilityState !== 'visible') return;
      if (Date.now() - lastActivityRef.current > INACTIVITY_THRESHOLD_MS) return;

      seqRef.current += 1;
      void sendEngagementHeartbeat({
        clientSessionId: sessionIdRef.current,
        sequence: seqRef.current,
        topicId: p.topicId,
        difficultyLevel: p.difficultyLevel,
        lessonRevision: p.lessonRevision,
        sectionId: p.sectionId,
      }).catch(() => {
        // Non-critical analytics pulse; silently skip transient errors.
      });
    };

    const onVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        lastActivityRef.current = Date.now();
        emitHeartbeat();
      }
    };

    document.addEventListener('visibilitychange', onVisibilityChange);

    // Send initial baseline pulse immediately on entering workspace
    emitHeartbeat();
    const timer = window.setInterval(emitHeartbeat, HEARTBEAT_INTERVAL_MS);

    return () => {
      window.clearInterval(timer);
      document.removeEventListener('visibilitychange', onVisibilityChange);
      for (const ev of events) {
        window.removeEventListener(ev, markActive);
      }
    };
  }, [enabled, topicId, difficultyLevel, lessonRevision, sectionId]);
}
