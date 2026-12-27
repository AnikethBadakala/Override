import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import {
  AlertCircle,
  CornerDownLeft,
  Loader2,
  Search,
  X,
} from 'lucide-react';
import { searchWithinTopic } from '../../lib/api';
import type {
  DifficultyLevel,
  TopicSearchResponse,
  TopicSectionSearchMatch,
} from '../../types';
import { HighlightedText } from '../search/HighlightedText';

type DifficultyFilter = 'all' | DifficultyLevel;

const FILTER_OPTIONS: { value: DifficultyFilter; label: string }[] = [
  { value: 'all', label: 'All Levels' },
  { value: 'beginner', label: 'Beginner' },
  { value: 'intermediate', label: 'Intermediate' },
  { value: 'advanced', label: 'Advanced' },
];

interface TopicSearchBarProps {
  topicId: string;
  initialQuery: string;
  autoOpenResults: boolean;
  isUniversal?: boolean;
  onNavigateMatch: (match: TopicSectionSearchMatch, query: string) => void;
  onDismissHighlight: () => void;
}

export function TopicSearchBar({
  topicId,
  initialQuery,
  autoOpenResults,
  isUniversal = false,
  onNavigateMatch,
  onDismissHighlight,
}: TopicSearchBarProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState(initialQuery);
  const [debouncedQuery, setDebouncedQuery] = useState(autoOpenResults ? initialQuery.trim() : '');
  const [difficulty, setDifficulty] = useState<DifficultyFilter>('all');
  const [page, setPage] = useState(1);
  const [panelOpen, setPanelOpen] = useState(autoOpenResults && initialQuery.trim().length >= 2);
  const [loading, setLoading] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [data, setData] = useState<TopicSearchResponse | null>(null);
  const [items, setItems] = useState<TopicSectionSearchMatch[]>([]);
  const [activeIdx, setActiveIdx] = useState(-1);

  // Keep local input synced if URL hl param changes externally (e.g. navigating from Dashboard).
  const prevTopicRef = useRef(topicId);
  useEffect(() => {
    if (prevTopicRef.current !== topicId) {
      prevTopicRef.current = topicId;
      setQuery(initialQuery);
      setDifficulty('all');
      setPage(1);
      setData(null);
      setItems([]);
      setError(null);
      setActiveIdx(-1);
      const shouldOpen = autoOpenResults && initialQuery.trim().length >= 2;
      setDebouncedQuery(shouldOpen ? initialQuery.trim() : '');
      setPanelOpen(shouldOpen);
    }
  }, [topicId, initialQuery, autoOpenResults]);

  useEffect(() => {
    const trimmed = query.trim();
    if (!panelOpen && trimmed.length < 2) {
      setDebouncedQuery('');
      return;
    }
    const timer = window.setTimeout(() => {
      setDebouncedQuery(trimmed);
      setPage(1);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [query, panelOpen]);

  useEffect(() => {
    if (!panelOpen || debouncedQuery.length < 2) {
      if (debouncedQuery.length < 2) {
        setData(null);
        setItems([]);
        setError(null);
        setLoading(false);
        setLoadingMore(false);
        setActiveIdx(-1);
      }
      return;
    }

    const controller = new AbortController();
    const isLoadMore = page > 1;
    if (isLoadMore) {
      setLoadingMore(true);
    } else {
      setLoading(true);
      setError(null);
    }

    searchWithinTopic(
      topicId,
      {
        q: debouncedQuery,
        difficulty: isUniversal || difficulty === 'all' ? undefined : difficulty,
        page,
        pageSize: 10,
      },
      controller.signal,
    )
      .then((res) => {
        if (controller.signal.aborted) return;
        setData(res);
        setItems((prev) => (isLoadMore ? [...prev, ...res.items] : res.items));
        if (!isLoadMore) {
          setActiveIdx(-1);
        }
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to search within this topic.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setLoading(false);
          setLoadingMore(false);
        }
      });

    return () => controller.abort();
  }, [topicId, debouncedQuery, difficulty, isUniversal, page, panelOpen]);

  const handleDismiss = useCallback(() => {
    setQuery('');
    setDebouncedQuery('');
    setDifficulty('all');
    setPage(1);
    setData(null);
    setItems([]);
    setError(null);
    setPanelOpen(false);
    setActiveIdx(-1);
    onDismissHighlight();
  }, [onDismissHighlight]);

  const handleSelectMatch = useCallback(
    (match: TopicSectionSearchMatch) => {
      const term = data?.query ?? debouncedQuery;
      setPanelOpen(false);
      setActiveIdx(-1);
      onNavigateMatch(match, term);
    },
    [data?.query, debouncedQuery, onNavigateMatch],
  );

  const handleFilterChange = (next: DifficultyFilter) => {
    setDifficulty(next);
    setPage(1);
    if (query.trim().length >= 2) {
      setPanelOpen(true);
    }
  };

  const handleKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Escape') {
      if (panelOpen) {
        setPanelOpen(false);
      } else {
        handleDismiss();
      }
      return;
    }
    if (!panelOpen || items.length === 0) return;

    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIdx((prev) => (prev + 1) % items.length);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIdx((prev) => (prev <= 0 ? items.length - 1 : prev - 1));
    } else if (e.key === 'Enter' && activeIdx >= 0 && items[activeIdx]) {
      e.preventDefault();
      handleSelectMatch(items[activeIdx]);
    }
  };

  const showResults = panelOpen && debouncedQuery.length >= 2;
  const hasMore = Boolean(data && items.length < data.totalSections);

  return (
    <section className="topic-search-wrap" aria-label="Search within this topic">
      <div className={`topic-search-controls${isUniversal ? ' is-universal' : ''}`}>
        <div className="topic-search-bar">
          <Search size={17} className="topic-search-icon" aria-hidden="true" />
          <input
            ref={inputRef}
            type="search"
            value={query}
            onFocus={() => {
              if (query.trim().length >= 2) {
                setDebouncedQuery(query.trim());
                setPanelOpen(true);
              }
            }}
            onChange={(e) => {
              const val = e.target.value;
              setQuery(val);
              if (val.trim().length >= 2) {
                setPanelOpen(true);
              } else {
                setPanelOpen(false);
              }
            }}
            onKeyDown={handleKeyDown}
            placeholder="Search within this topic..."
            aria-label="Search within this topic"
            autoComplete="off"
            spellCheck={false}
            className="topic-search-input"
          />
          {loading ? (
            <Loader2 size={15} className="spin topic-search-spinner" aria-hidden="true" />
          ) : query.length > 0 ? (
            <button
              type="button"
              className="topic-search-clear"
              onClick={handleDismiss}
              aria-label="Dismiss search and clear filter"
              title="Dismiss search"
            >
              <X size={15} />
            </button>
          ) : null}
        </div>

        {!isUniversal ? (
          <div
            className="topic-search-filters"
            role="group"
            aria-label="Filter topic search results by difficulty"
            style={{ display: 'flex', alignItems: 'center', gap: '0.35rem', flexWrap: 'wrap' }}
          >
            <span
              className="stat-subtext"
              style={{ fontWeight: 600, fontSize: '0.76rem', textTransform: 'uppercase', letterSpacing: '0.03em', marginRight: '0.15rem' }}
            >
              Search filter:
            </span>
            {FILTER_OPTIONS.map((opt) => (
              <button
                key={opt.value}
                type="button"
                className={`topic-search-filter-btn ${difficulty === opt.value ? 'active' : ''}`}
                aria-pressed={difficulty === opt.value}
                onClick={() => handleFilterChange(opt.value)}
              >
                {opt.label}
              </button>
            ))}
          </div>
        ) : null}
      </div>

      {showResults ? (
        <div className="topic-search-panel card-surface" role="region" aria-live="polite">
          <div className="topic-search-panel-header">
            <span className="topic-search-meta">
              {loading && !data ? (
                'Searching within this topic...'
              ) : error ? (
                'Search error'
              ) : data ? (
                <>
                  {data.totalSections} matching section{data.totalSections === 1 ? '' : 's'} for “{data.query}”
                  {!isUniversal && difficulty !== 'all' ? ` in ${difficulty}` : ''}
                </>
              ) : null}
            </span>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={handleDismiss}
            >
              <X size={13} />
              Dismiss search
            </button>
          </div>

          {error ? (
            <div className="topic-search-state error">
              <AlertCircle size={17} aria-hidden="true" />
              <span>{error}</span>
            </div>
          ) : loading && items.length === 0 ? (
            <div className="topic-search-state">
              <Loader2 size={17} className="spin" aria-hidden="true" />
              <span>Finding matching sections in this topic...</span>
            </div>
          ) : data && items.length === 0 ? (
            <div className="topic-search-state">
              <span>
                No sections matched <strong>“{data.query}”</strong>
                {!isUniversal && difficulty !== 'all' ? ` at the ${difficulty} level` : ''}.{' '}
                {isUniversal
                  ? 'Try another keyword.'
                  : 'Try another keyword or switch to All Levels.'}
              </span>
            </div>
          ) : data ? (
            <>
              <div className="topic-search-results">
                {items.map((match, idx) => {
                  const isSelected = idx === activeIdx;
                  const badgeTone =
                    match.difficultyLevel === 'advanced'
                      ? 'badge-coral'
                      : match.difficultyLevel === 'intermediate'
                        ? 'badge-peach'
                        : 'badge-mint';
                  const snippetList = match.snippets.length > 0 ? match.snippets : [match.snippet];

                  return (
                    <button
                      key={`${match.difficultyLevel}:${match.sectionId}`}
                      type="button"
                      className={`topic-search-result-row ${isSelected ? 'is-active' : ''}`}
                      onClick={() => handleSelectMatch(match)}
                    >
                      <div className="topic-search-result-body">
                        {match.hierarchyPath ? (
                          <div className="topic-search-path">
                            <HighlightedText text={match.hierarchyPath} query={data.query} />
                          </div>
                        ) : null}
                        <div className="topic-search-result-top">
                          {!isUniversal ? (
                            <span className={`badge ${badgeTone}`}>{match.difficultyLevel}</span>
                          ) : null}
                          <strong className="topic-search-result-title">
                            <HighlightedText text={match.sectionTitle} query={data.query} />
                          </strong>
                          {match.matchCount > 1 ? (
                            <span className="badge badge-neutral">
                              {match.matchCount} matches
                            </span>
                          ) : null}
                        </div>
                        <div className="topic-search-snippets">
                          {snippetList.map((snip, sIdx) => (
                            <p key={sIdx} className="topic-search-snippet">
                              <HighlightedText text={snip} query={data.query} />
                            </p>
                          ))}
                        </div>
                      </div>
                      <CornerDownLeft size={14} className="topic-search-enter" aria-hidden="true" />
                    </button>
                  );
                })}
              </div>

              {hasMore ? (
                <div className="topic-search-load-more">
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    disabled={loadingMore}
                    onClick={() => setPage((p) => p + 1)}
                  >
                    {loadingMore ? (
                      <>
                        <Loader2 size={14} className="spin" aria-hidden="true" />
                        Loading...
                      </>
                    ) : (
                      `Load more sections (${data.totalSections - items.length} remaining)`
                    )}
                  </button>
                </div>
              ) : null}
            </>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}
