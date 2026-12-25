import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { AlertTriangle, Bookmark, ExternalLink, Search, Trash2 } from 'lucide-react';
import { fetchBookmarksFiltered, fetchLibraryOverview, removeBookmarkById } from '../../lib/api';
import type { BookmarkItem, LibraryCategorySummary } from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Toast } from '../../components/SharedUI';

const TYPE_LABELS: Record<string, string> = {
  topic: 'Topic',
  difficulty: 'Difficulty Level',
  section: 'Section',
};

export function BookmarksPage() {
  const [items, setItems] = useState<BookmarkItem[]>([]);
  const [categories, setCategories] = useState<LibraryCategorySummary[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  const [query, setQuery] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [difficulty, setDifficulty] = useState('');
  const [bookmarkType, setBookmarkType] = useState('');
  const [sort, setSort] = useState<'recent' | 'alpha'>('recent');

  const loadBookmarks = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const res = await fetchBookmarksFiltered(
          {
            q: query.trim() || undefined,
            categoryId: categoryId || undefined,
            difficulty: difficulty || undefined,
            type: bookmarkType || undefined,
            sort,
          },
          signal,
        );
        setItems(res);
      } catch (err) {
        if (!signal?.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to load bookmarks.');
        }
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [query, categoryId, difficulty, bookmarkType, sort],
  );

  useEffect(() => {
    const controller = new AbortController();
    fetchLibraryOverview(controller.signal)
      .then((ov) => setCategories(ov.categories))
      .catch(() => {});
    return () => controller.abort();
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      void loadBookmarks(controller.signal);
    }, 180);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadBookmarks]);

  const handleRemove = async (bm: BookmarkItem) => {
    if (busyId) return;
    setBusyId(bm.id);
    try {
      await removeBookmarkById(bm.id);
      setItems((prev) => prev.filter((x) => x.id !== bm.id));
      setToastMsg('Bookmark removed.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to remove bookmark.');
    } finally {
      setBusyId(null);
    }
  };

  const hasFilters = useMemo(
    () => Boolean(query.trim() || categoryId || difficulty || bookmarkType),
    [query, categoryId, difficulty, bookmarkType],
  );

  const buildOpenUrl = (bm: BookmarkItem): string => {
    const params = new URLSearchParams();
    if (bm.difficultyLevel) params.set('level', bm.difficultyLevel);
    if (bm.sectionId && bm.sectionAvailable !== false) params.set('section', bm.sectionId);
    const qs = params.toString();
    return `/workspace/${encodeURIComponent(bm.topicId)}${qs ? `?${qs}` : ''}`;
  };

  return (
    <div className="dashboard-page">
      <div className="bento-card" style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: '1rem' }}>
        <div>
          <h1 style={{ fontSize: '1.45rem', display: 'flex', alignItems: 'center', gap: '0.55rem', margin: 0 }}>
            <Bookmark size={22} style={{ color: 'var(--color-lavender)' }} />
            Bookmarks
          </h1>
          <p className="page-subtitle" style={{ marginTop: '0.25rem' }}>
            Jump straight back to your saved topics, difficulty levels, and exact learning sections.
          </p>
        </div>
        <span className="badge badge-lavender">
          {items.length} Saved
        </span>
      </div>

      <div className="bento-card" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))', gap: '0.75rem', alignItems: 'center' }}>
        <div style={{ position: 'relative', display: 'flex', alignItems: 'center', gridColumn: 'span 1' }}>
          <Search size={15} style={{ position: 'absolute', left: '0.75rem', color: 'var(--color-text-muted)' }} aria-hidden="true" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Search bookmarks..."
            aria-label="Search bookmarks"
            className="form-input"
            style={{ width: '100%', paddingLeft: '2.1rem' }}
          />
        </div>

        <select className="form-input" value={categoryId} onChange={(e) => setCategoryId(e.target.value)} aria-label="Filter by category">
          <option value="">All Categories</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </select>

        <select className="form-input" value={difficulty} onChange={(e) => setDifficulty(e.target.value)} aria-label="Filter by difficulty">
          <option value="">All Difficulties</option>
          <option value="beginner">Beginner</option>
          <option value="intermediate">Intermediate</option>
          <option value="advanced">Advanced</option>
        </select>

        <select className="form-input" value={bookmarkType} onChange={(e) => setBookmarkType(e.target.value)} aria-label="Filter by bookmark type">
          <option value="">All Types</option>
          <option value="topic">Topic</option>
          <option value="difficulty">Difficulty Level</option>
          <option value="section">Section</option>
        </select>

        <select className="form-input" value={sort} onChange={(e) => setSort(e.target.value as 'recent' | 'alpha')} aria-label="Sort bookmarks">
          <option value="recent">Recently Added</option>
          <option value="alpha">Alphabetical</option>
        </select>
      </div>

      {loading ? (
        <LoadingState label="Loading your bookmarks..." />
      ) : error ? (
        <ErrorState message={error} onRetry={() => void loadBookmarks()} />
      ) : items.length === 0 ? (
        <EmptyState
          icon={<Bookmark size={24} />}
          title={hasFilters ? 'No bookmarks match your filters' : 'No bookmarks yet'}
          description={
            hasFilters
              ? 'Try clearing one or more filters to view all your saved items.'
              : 'Bookmark any topic, difficulty level, or learning section inside the Library or Learning Workspace.'
          }
          action={
            hasFilters ? (
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => {
                  setQuery('');
                  setCategoryId('');
                  setDifficulty('');
                  setBookmarkType('');
                }}
              >
                Clear Filters
              </button>
            ) : (
              <Link to="/library" className="btn btn-primary">
                Browse Library
              </Link>
            )
          }
        />
      ) : (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))', gap: '1rem' }}>
          {items.map((bm) => {
            const unavailable = bm.availability !== 'Available';
            const bmType = bm.bookmarkType ?? 'topic';
            const typeLabel = TYPE_LABELS[bmType] ?? 'Topic';

            return (
              <article key={bm.id} className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '0.7rem' }}>
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '0.5rem', flexWrap: 'wrap' }}>
                  <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                    <span className="badge badge-lavender">{typeLabel}</span>
                    {bm.difficultyLevel ? (
                      <span className={`badge ${bm.difficultyLevel === 'advanced' ? 'badge-coral' : bm.difficultyLevel === 'intermediate' ? 'badge-peach' : 'badge-mint'}`}>
                        {bm.difficultyLevel}
                      </span>
                    ) : null}
                  </div>
                  {unavailable ? (
                    <span className="badge badge-danger">
                      {bm.availability === 'SectionRemoved'
                        ? 'Section Removed'
                        : bm.availability === 'Archived'
                          ? 'Archived'
                          : 'Unavailable'}
                    </span>
                  ) : bm.isMastered ? (
                    <span className="badge badge-success">Mastered</span>
                  ) : null}
                </div>

                <div>
                  <h2 style={{ fontSize: '1.05rem', margin: 0 }}>{bm.topicTitle}</h2>
                  <p style={{ fontSize: '0.8rem', color: 'var(--color-text-secondary)', marginTop: '0.2rem' }}>
                    {bm.trackName ?? 'Uncategorized'}
                    {bm.moduleName ? ` · ${bm.moduleName}` : ''}
                  </p>
                  {bm.sectionTitle ? (
                    <p style={{ fontSize: '0.85rem', marginTop: '0.35rem', fontWeight: 600 }}>
                      Section: {bm.sectionTitle}
                    </p>
                  ) : null}
                </div>

                {unavailable ? (
                  <div
                    style={{
                      display: 'flex',
                      alignItems: 'flex-start',
                      gap: '0.45rem',
                      fontSize: '0.78rem',
                      padding: '0.55rem 0.65rem',
                      borderRadius: 'var(--radius-md)',
                      background: 'var(--color-warning-bg)',
                      color: 'var(--color-warning)',
                    }}
                  >
                    <AlertTriangle size={14} style={{ flexShrink: 0, marginTop: 2 }} />
                    <span>
                      {bm.availability === 'SectionRemoved'
                        ? `This section is no longer in the active revision (Rev ${bm.activeRevision ?? 'latest'}). Content was not redirected.`
                        : bm.availability === 'Archived'
                          ? 'This topic has been archived by an administrator and is currently unavailable.'
                          : 'This topic is currently unpublished or unavailable.'}
                    </span>
                  </div>
                ) : (
                  <div>
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.75rem', marginBottom: '0.25rem', color: 'var(--color-text-secondary)' }}>
                      <span>Progress ({bm.progressStatus ?? 'NotStarted'})</span>
                      <span>{bm.progressPercent ?? 0}%</span>
                    </div>
                    <ProgressBar value={bm.progressPercent ?? 0} tone="mint" size="sm" label="Bookmark learning progress" />
                  </div>
                )}

                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginTop: 'auto', paddingTop: '0.4rem', borderTop: '1px solid var(--color-border)' }}>
                  <span style={{ fontSize: '0.74rem', color: 'var(--color-text-muted)' }}>
                    Saved {new Date(bm.createdAtUtc).toLocaleDateString()}
                  </span>
                  <div style={{ display: 'flex', gap: '0.45rem' }}>
                    {!unavailable ? (
                      <Link to={buildOpenUrl(bm)} className="btn btn-primary btn-sm">
                        <ExternalLink size={13} /> Open
                      </Link>
                    ) : null}
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      disabled={busyId === bm.id}
                      onClick={() => void handleRemove(bm)}
                      aria-label={`Remove bookmark for ${bm.topicTitle}`}
                    >
                      <Trash2 size={13} /> Remove
                    </button>
                  </div>
                </div>
              </article>
            );
          })}
        </div>
      )}

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
