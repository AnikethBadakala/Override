import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { ChevronLeft, ChevronRight, Info, Pause, Play } from 'lucide-react';
import type { QuoteItem } from '../../types/quote';

const ROTATION_INTERVAL_MS = 3000;

function shuffleQuotes(items: QuoteItem[], lastId?: string): QuoteItem[] {
  const copy = [...items];
  for (let i = copy.length - 1; i > 0; i -= 1) {
    const j = Math.floor(Math.random() * (i + 1));
    [copy[i], copy[j]] = [copy[j], copy[i]];
  }
  if (copy.length > 1 && lastId && copy[0].id === lastId) {
    const swapIndex = 1 + Math.floor(Math.random() * (copy.length - 1));
    [copy[0], copy[swapIndex]] = [copy[swapIndex], copy[0]];
  }
  return copy;
}

function getQuoteSizeClass(length: number): string {
  if (length <= 55) return 'quote-size-xl';
  if (length <= 115) return 'quote-size-lg';
  if (length <= 190) return 'quote-size-md';
  return 'quote-size-sm';
}

interface QuoteRotatorProps {
  quotes: QuoteItem[];
}

export function QuoteRotator({ quotes }: QuoteRotatorProps) {
  const enabledQuotes = useMemo(() => quotes.filter((q) => q.enabled), [quotes]);

  const [deck, setDeck] = useState<QuoteItem[]>(() => shuffleQuotes(enabledQuotes));
  const [index, setIndex] = useState(0);
  const [userPaused, setUserPaused] = useState(false);
  const [isHovered, setIsHovered] = useState(false);
  const [isFocused, setIsFocused] = useState(false);
  const [isTabHidden, setIsTabHidden] = useState(
    typeof document !== 'undefined' ? document.hidden : false,
  );
  const [prefersReducedMotion, setPrefersReducedMotion] = useState(false);
  const [showContext, setShowContext] = useState(false);
  const [history, setHistory] = useState<QuoteItem[]>([]);

  const deckRef = useRef(deck);
  const indexRef = useRef(index);
  deckRef.current = deck;
  indexRef.current = index;

  useEffect(() => {
    const media = window.matchMedia('(prefers-reduced-motion: reduce)');
    setPrefersReducedMotion(media.matches);
    const handler = (event: MediaQueryListEvent) => setPrefersReducedMotion(event.matches);
    media.addEventListener('change', handler);
    return () => media.removeEventListener('change', handler);
  }, []);

  useEffect(() => {
    const onVisibilityChange = () => setIsTabHidden(document.hidden);
    document.addEventListener('visibilitychange', onVisibilityChange);
    return () => document.removeEventListener('visibilitychange', onVisibilityChange);
  }, []);

  const currentQuote = deck[index] ?? enabledQuotes[0];

  const goNext = useCallback(() => {
    if (enabledQuotes.length === 0) return;
    setShowContext(false);
    const active = deckRef.current[indexRef.current];
    if (active) {
      setHistory((prev) => [...prev.slice(-20), active]);
    }
    if (indexRef.current + 1 < deckRef.current.length) {
      setIndex((i) => i + 1);
    } else {
      const nextDeck = shuffleQuotes(enabledQuotes, active?.id);
      setDeck(nextDeck);
      setIndex(0);
    }
  }, [enabledQuotes]);

  const goPrev = useCallback(() => {
    setShowContext(false);
    setHistory((prev) => {
      if (prev.length === 0) return prev;
      const previous = prev[prev.length - 1];
      const existingIdx = deckRef.current.findIndex((q) => q.id === previous.id);
      if (existingIdx >= 0) {
        setIndex(existingIdx);
      } else {
        setDeck((d) => [previous, ...d]);
        setIndex(0);
      }
      return prev.slice(0, -1);
    });
  }, []);

  const isEffectivelyPaused =
    userPaused || isHovered || isFocused || isTabHidden || prefersReducedMotion;

  useEffect(() => {
    if (isEffectivelyPaused || enabledQuotes.length <= 1) return;
    const timer = window.setInterval(goNext, ROTATION_INTERVAL_MS);
    return () => window.clearInterval(timer);
  }, [isEffectivelyPaused, enabledQuotes.length, goNext]);

  if (!currentQuote) {
    return null;
  }

  const sizeClass = getQuoteSizeClass(currentQuote.text.length);

  return (
    <div
      className="quote-rotator"
      onMouseEnter={() => setIsHovered(true)}
      onMouseLeave={() => setIsHovered(false)}
      onFocusCapture={() => setIsFocused(true)}
      onBlurCapture={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) {
          setIsFocused(false);
        }
      }}
    >
      <div className="quote-stage" aria-live="polite" aria-atomic="true">
        <blockquote key={currentQuote.id} className={`quote-text ${sizeClass}`}>
          “{currentQuote.text}”
        </blockquote>

        <div className="quote-meta">
          {currentQuote.character ? (
            <span className="quote-attribution">
              — {currentQuote.character}
              {currentQuote.anime ? `, ${currentQuote.anime}` : ''}
            </span>
          ) : (
            <span className="quote-attribution">Personal motto</span>
          )}

          {currentQuote.category === 'anime' && !currentQuote.attributionVerified ? (
            <span
              className="quote-unverified"
              title="Supplied quote; canonical wording and attribution have not been independently verified."
            >
              Unverified attribution
            </span>
          ) : null}

          {currentQuote.context ? (
            <button
              type="button"
              className="quote-info-btn"
              onClick={() => setShowContext((v) => !v)}
              aria-expanded={showContext}
              aria-label="Toggle quote scene context"
              title="Show scene context"
            >
              <Info size={14} />
              <span>Context</span>
            </button>
          ) : null}
        </div>

        {showContext && currentQuote.context ? (
          <p className="quote-context-note">{currentQuote.context}</p>
        ) : null}
      </div>

      <div className="quote-controls">
        <div className="quote-btn-group">
          <button
            type="button"
            className="hero-ctrl-btn"
            onClick={goPrev}
            disabled={history.length === 0}
            aria-label="Previous quote"
            title="Previous quote"
          >
            <ChevronLeft size={16} />
          </button>
          <button
            type="button"
            className="hero-ctrl-btn"
            onClick={() => setUserPaused((p) => !p)}
            aria-label={userPaused ? 'Resume quote rotation' : 'Pause quote rotation'}
            title={userPaused ? 'Resume rotation' : 'Pause rotation'}
          >
            {userPaused ? <Play size={15} /> : <Pause size={15} />}
          </button>
          <button
            type="button"
            className="hero-ctrl-btn"
            onClick={goNext}
            aria-label="Next quote"
            title="Next quote"
          >
            <ChevronRight size={16} />
          </button>
        </div>

        <span className="quote-status-label">
          {prefersReducedMotion
            ? 'Reduced motion: manual'
            : userPaused
              ? 'Paused'
              : isHovered || isFocused
                ? 'Paused (reading)'
                : 'Auto-rotating · 3s'}
        </span>
      </div>
    </div>
  );
}
