import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { AlertCircle, ChevronLeft, ChevronRight, CornerDownLeft, Loader2, Search, X } from 'lucide-react';
import { globalSearch } from '../lib/api';
import type { GlobalSearchResponse } from '../types';

function escapeRegex(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

export function HighlightedText({ text, query }: { text: string; query: string }): ReactNode {
  const tokens = useMemo(() => {
    const trimmed = query.trim();
    if (!trimmed) return [];
    const parts = trimmed
      .split(/[\s,;()[\]"']+/)
      .map((t) => t.trim())
      .filter((t) => t.length >= 2)
      .slice(0, 8);
    if (parts.length === 0 && trimmed.length >= 2) return [trimmed];
    return Array.from(new Set(parts)).sort((a, b) => b.length - a.length);
  }, [query]);

  if (!text || tokens.length === 0) return text;

  const pattern = new RegExp(`(${tokens.map(escapeRegex).join('|')})`, 'gi');
  const segments = text.split(pattern);

  return (
    <>
      {segments.map((seg, idx) => {
        const isMatch = tokens.some((t) => t.toLowerCase() === seg.toLowerCase());
        return isMatch ? (
          <mark key={idx} className="search-highlight">
            {seg}
          </mark>
        ) : (
          <span key={idx}>{seg}</span>
        );
      })}
    </>
  );
}

interface NavOption {
  url: string;
  key: string;
}

const MATCH_SOURCE_LABELS: Record<string, string> = {
  'title-exact': 'Exact Topic Match',
  title: 'Topic Title',
  'section-title': 'Section Title',
  tag: 'Tag',
  description: 'Description',
  objective: 'Objective',
  content: 'Content',
};

export function GlobalSearchBar() {
  const navigate = useNavigate();
  const inputRef = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState('');
  const [debouncedQuery, setDebouncedQuery] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [data, setData] = useState<GlobalSearchResponse | null>(null);
  const [activeIdx, setActiveIdx] = useState(-1);

  useEffect(() => {
    const trimmed = query.trim();
    const timer = window.setTimeout(() => {
      setDebouncedQuery(trimmed);
      setPage(1);
    }, 280);
    return () => window.clearTimeout(timer);
  }, [query]);

  useEffect(() => {
    if (debouncedQuery.length < 2) {
      setData(null);
      setError(null);
      setLoading(false);
      setActiveIdx(-1);
      return;
    }

    const controller = new AbortController();
    setLoading(true);
    setError(null);

    globalSearch({ q: debouncedQuery, page, pageSize: 8 }, controller.signal)
      .then((res) => {
        setData(res);
        setActiveIdx(-1);
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to search learning content.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [debouncedQuery, page]);

  const navOptions = useMemo<NavOption[]>(() => {
    if (!data) return [];
    const options: NavOption[] = [];
    const hl = encodeURIComponent(data.query);
    for (const group of data.groups) {
      if (group.matches.length === 0) {
        options.push({
          key: `topic:${group.topicId}`,
          url: `/workspace/${encodeURIComponent(group.topicId)}?hl=${hl}`,
        });
      } else {
        for (const match of group.matches) {
          options.push({
            key: `sec:${group.topicId}:${match.difficultyLevel}:${match.sectionId}`,
            url: `/workspace/${encodeURIComponent(group.topicId)}?level=${encodeURIComponent(match.difficultyLevel)}&section=${encodeURIComponent(match.sectionId)}&hl=${hl}`,
          });
        }
      }
    }
    return options;
  }, [data]);

  const goTo = useCallback(
    (url: string) => {
      navigate(url);
    },
    [navigate],
  );

  const handleClear = () => {
    setQuery('');
    setDebouncedQuery('');
    setData(null);
    setError(null);
    setActiveIdx(-1);
    inputRef.current?.focus();
  };

  const handleKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Escape') {
      handleClear();
      return;
    }
    if (navOptions.length === 0) return;

    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIdx((prev) => (prev + 1) % navOptions.length);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIdx((prev) => (prev <= 0 ? navOptions.length - 1 : prev - 1));
    } else if (e.key === 'Enter' && activeIdx >= 0 && navOptions[activeIdx]) {
      e.preventDefault();
      goTo(navOptions[activeIdx].url);
    }
  };

  const totalPages = data ? Math.max(1, Math.ceil(data.totalTopics / data.pageSize)) : 1;
  const showPanel = debouncedQuery.length >= 2;
  let optionCursor = 0;

  return (
    <section className="global-search-wrap" aria-label="Global knowledge search">
      <div className="global-search-bar">
        <Search size={19} className="global-search-icon" aria-hidden="true" />
        <input
          ref={inputRef}
          type="search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={handleKeyDown}
          placeholder="Search topics, concepts, code and learning content..."
          aria-label="Search topics, concepts, code and learning content"
          autoComplete="off"
          spellCheck={false}
          className="global-search-input"
        />
        {loading ? (
          <Loader2 size={17} className="spin global-search-spinner" aria-hidden="true" />
        ) : query.length > 0 ? (
          <button
            type="button"
            className="global-search-clear"
            onClick={handleClear}
            aria-label="Clear search"
          >
            <X size={16} />
          </button>
        ) : null}
      </div>

      {showPanel ? (
        <div className="global-search-panel" role="region" aria-live="polite">
          {error ? (
            <div className="global-search-state error">
              <AlertCircle size={18} aria-hidden="true" />
              <span>{error}</span>
            </div>
          ) : loading && !data ? (
            <div className="global-search-state">
              <Loader2 size={18} className="spin" aria-hidden="true" />
              <span>Searching published learning content...</span>
            </div>
          ) : data && data.groups.length === 0 ? (
            <div className="global-search-state">
              <span>
                No published content matched <strong>“{data.query}”</strong>. Try another keyword or technical term.
              </span>
            </div>
          ) : data ? (
            <>
              <div className="global-search-meta">
                <span>
                  {data.totalTopics} topic{data.totalTopics === 1 ? '' : 's'} · {data.totalMatches}{' '}
                  match{data.totalMatches === 1 ? '' : 'es'} for “{data.query}”
                </span>
                <span className="global-search-hint">Use ↑↓ and Enter to jump directly</span>
              </div>

              <div className="global-search-groups">
                {data.groups.map((group) => {
                  const hasSections = group.matches.length > 0;
                  const topicUrl = `/workspace/${encodeURIComponent(group.topicId)}?hl=${encodeURIComponent(data.query)}`;

                  return (
                    <div key={group.topicId} className="search-topic-group">
                      <div className="search-topic-header">
                        <div>
                          <button
                            type="button"
                            className="search-topic-title-btn"
                            onClick={() => goTo(topicUrl)}
                          >
                            <HighlightedText text={group.topicTitle} query={data.query} />
                          </button>
                          <div className="search-topic-crumbs">
                            {group.categoryName ?? 'Uncategorized'}
                            {group.collectionName ? ` · ${group.collectionName}` : ''}
                            {` · Rev ${group.lessonRevision}`}
                          </div>
                        </div>
                        <span className="badge badge-lavender">
                          {MATCH_SOURCE_LABELS[group.topMatchSource] ?? 'Match'}
                        </span>
                      </div>

                      {!hasSections ? (() => {
                        const myIdx = optionCursor++;
                        const isSelected = myIdx === activeIdx;
                        return (
                          <button
                            type="button"
                            className={`search-match-row ${isSelected ? 'is-active' : ''}`}
                            onClick={() => goTo(topicUrl)}
                          >
                            <div className="search-match-snippet">
                              <HighlightedText text={group.snippet} query={data.query} />
                            </div>
                            <CornerDownLeft size={14} className="search-match-enter" aria-hidden="true" />
                          </button>
                        );
                      })() : (
                        <div className="search-match-list">
                          {group.matches.map((match) => {
                            const myIdx = optionCursor++;
                            const isSelected = myIdx === activeIdx;
                            const url = `/workspace/${encodeURIComponent(group.topicId)}?level=${encodeURIComponent(match.difficultyLevel)}&section=${encodeURIComponent(match.sectionId)}&hl=${encodeURIComponent(data.query)}`;

                            return (
                              <button
                                key={`${group.topicId}:${match.difficultyLevel}:${match.sectionId}`}
                                type="button"
                                className={`search-match-row ${isSelected ? 'is-active' : ''}`}
                                onClick={() => goTo(url)}
                              >
                                <div className="search-match-body">
                                  <div className="search-match-top">
                                    <span className={`badge ${match.difficultyLevel === 'advanced' ? 'badge-coral' : match.difficultyLevel === 'intermediate' ? 'badge-peach' : 'badge-mint'}`}>
                                      {match.difficultyLevel}
                                    </span>
                                    <strong className="search-match-section">
                                      <HighlightedText text={match.sectionTitle} query={data.query} />
                                    </strong>
                                  </div>
                                  <p className="search-match-snippet">
                                    <HighlightedText text={match.snippet} query={data.query} />
                                  </p>
                                </div>
                                <CornerDownLeft size={14} className="search-match-enter" aria-hidden="true" />
                              </button>
                            );
                          })}
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>

              {totalPages > 1 ? (
                <div className="global-search-pagination">
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    disabled={page <= 1}
                    onClick={() => setPage((p) => Math.max(1, p - 1))}
                  >
                    <ChevronLeft size={14} /> Prev
                  </button>
                  <span>
                    Page {page} of {totalPages}
                  </span>
                  <button
                    type="button"
                    className="btn btn-secondary btn-sm"
                    disabled={page >= totalPages}
                    onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                  >
                    Next <ChevronRight size={14} />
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
