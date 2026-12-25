import { useCallback, useEffect, useRef, useState, type KeyboardEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { AlertCircle, ArrowRight, ChevronLeft, ChevronRight, Loader2, Search, X } from 'lucide-react';
import { globalSearch } from '../lib/api';
import type { GlobalTopicSearchItem, GlobalTopicSearchResponse } from '../types';
import { HighlightedText } from './search/HighlightedText';

export { HighlightedText };

export function GlobalSearchBar() {
  const navigate = useNavigate();
  const inputRef = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState('');
  const [debouncedQuery, setDebouncedQuery] = useState('');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [data, setData] = useState<GlobalTopicSearchResponse | null>(null);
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

    globalSearch({ q: debouncedQuery, page, pageSize: 10 }, controller.signal)
      .then((res) => {
        setData(res);
        setActiveIdx(-1);
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to search learning topics.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [debouncedQuery, page]);

  const openTopic = useCallback(
    (item: GlobalTopicSearchItem, searchTerm: string) => {
      const hl = encodeURIComponent(searchTerm);
      navigate(`/workspace/${encodeURIComponent(item.topicId)}?hl=${hl}`);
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

  const items = data?.items ?? [];

  const handleKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Escape') {
      handleClear();
      return;
    }
    if (items.length === 0 || !data) return;

    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIdx((prev) => (prev + 1) % items.length);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIdx((prev) => (prev <= 0 ? items.length - 1 : prev - 1));
    } else if (e.key === 'Enter' && activeIdx >= 0 && items[activeIdx]) {
      e.preventDefault();
      openTopic(items[activeIdx], data.query);
    }
  };

  const totalPages = data ? Math.max(1, Math.ceil(data.totalTopics / data.pageSize)) : 1;
  const showPanel = debouncedQuery.length >= 2;

  return (
    <section className="global-search-wrap" aria-label="Global topic search">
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
              <span>Searching published topics...</span>
            </div>
          ) : data && data.items.length === 0 ? (
            <div className="global-search-state">
              <span>
                No published topics matched <strong>“{data.query}”</strong>. Try another keyword or technical term.
              </span>
            </div>
          ) : data ? (
            <>
              <div className="global-search-meta">
                <span>
                  {data.totalTopics} matching topic{data.totalTopics === 1 ? '' : 's'} for “{data.query}”
                </span>
                <span className="global-search-hint">Use ↑↓ and Enter to open a topic</span>
              </div>

              <div className="global-search-topic-list" role="listbox" aria-label="Matching topics">
                {data.items.map((item, idx) => {
                  const isSelected = idx === activeIdx;
                  return (
                    <button
                      key={item.topicId}
                      type="button"
                      role="option"
                      aria-selected={isSelected}
                      className={`search-topic-row ${isSelected ? 'is-active' : ''}`}
                      onClick={() => openTopic(item, data.query)}
                    >
                      <div className="search-topic-row-body">
                        <div className="search-topic-row-title">
                          <HighlightedText text={item.topicTitle} query={data.query} />
                        </div>
                        <div className="search-topic-crumbs">
                          {item.categoryName ?? 'Uncategorized'}
                          {item.collectionName ? ` · ${item.collectionName}` : ''}
                        </div>
                        {item.topicDescription ? (
                          <p className="search-topic-desc">
                            <HighlightedText text={item.topicDescription} query={data.query} />
                          </p>
                        ) : null}
                      </div>
                      <span className="search-topic-nav" aria-hidden="true">
                        <ArrowRight size={17} />
                      </span>
                    </button>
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
