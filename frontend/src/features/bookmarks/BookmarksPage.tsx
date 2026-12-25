import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { AlertTriangle, Bookmark, ExternalLink, FolderGit2, Search, Trash2, X } from 'lucide-react';
import { fetchBookmarksFiltered, fetchLibraryOverview, removeBookmarkById } from '../../lib/api';
import { fetchProjectBookmarks, removeProjectBookmark } from '../projects/projectApi';
import type { ProjectBookmarkItem } from '../projects/projectTypes';
import type { BookmarkItem, LibraryCategorySummary } from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Toast } from '../../components/SharedUI';

const TYPE_LABELS: Record<string, string> = {
  topic: 'Topic',
  difficulty: 'Difficulty Level',
  section: 'Section',
};

const PROGRESS_LABELS: Record<string, string> = {
  NotStarted: 'Not Started',
  InProgress: 'In Progress',
  Completed: 'Completed',
  Mastered: 'Mastered',
};

function formatProgressStatus(status?: string | null): string {
  if (!status) return 'Not Started';
  return PROGRESS_LABELS[status] ?? status.replace(/([a-z])([A-Z])/g, '$1 $2');
}

export function BookmarksPage() {
  const [items, setItems] = useState<BookmarkItem[]>([]);
  const [projectBookmarks, setProjectBookmarks] = useState<ProjectBookmarkItem[]>([]);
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
    fetchProjectBookmarks(controller.signal)
      .then(setProjectBookmarks)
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

      <div className="bento-card filter-toolbar">
        <div className="search-control">
          <Search size={16} className="search-control-icon" aria-hidden="true" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Search bookmarks..."
            aria-label="Search bookmarks"
            className="form-input"
          />
          {query.length > 0 ? (
            <button
              type="button"
              className="search-control-clear"
              onClick={() => setQuery('')}
              aria-label="Clear bookmark search"
            >
              <X size={13} />
            </button>
          ) : null}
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
        <div className="bookmarks-grid">
          {items.map((bm) => {
            const unavailable = bm.availability !== 'Available';
            const bmType = bm.bookmarkType ?? 'topic';
            const typeLabel = TYPE_LABELS[bmType] ?? 'Topic';

            return (
              <article key={bm.id} className="bento-card bookmark-card">
                <div className="bookmark-card-top">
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

                <div className="bookmark-card-body">
                  <h2 style={{ fontSize: '1.05rem', margin: 0 }}>{bm.topicTitle}</h2>
                  <p style={{ fontSize: '0.8rem', color: 'var(--color-text-secondary)' }}>
                    {bm.trackName ?? 'Uncategorized'}
                    {bm.moduleName ? ` · ${bm.moduleName}` : ''}
                  </p>
                  {bm.sectionTitle ? (
                    <div style={{ marginTop: '0.25rem' }}>
                      {bm.hierarchyPath ? (
                        <p style={{ fontSize: '0.75rem', fontWeight: 600, color: 'var(--color-lavender)', margin: '0 0 0.12rem', overflowWrap: 'anywhere' }}>
                          {bm.hierarchyPath}
                        </p>
                      ) : null}
                      <p style={{ fontSize: '0.85rem', fontWeight: 600, margin: 0 }}>
                        Section: {bm.sectionTitle}
                      </p>
                    </div>
                  ) : null}
                </div>

                {unavailable ? (
                  <div
                    style={{
                      display: 'flex',
                      alignItems: 'flex-start',
                      gap: '0.45rem',
                      fontSize: '0.78rem',
                      padding: '0.6rem 0.72rem',
                      borderRadius: 'var(--radius-md)',
                      background: 'var(--color-warning-bg)',
                      color: 'var(--color-warning)',
                      border: '1px solid rgba(194, 65, 12, 0.2)',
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
                  <div className="bookmark-card-progress">
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.76rem', fontWeight: 600, marginBottom: '0.35rem', color: 'var(--color-text-secondary)' }}>
                      <span>{formatProgressStatus(bm.progressStatus)}</span>
                      <span className="tabular-nums">{bm.progressPercent ?? 0}%</span>
                    </div>
                    <ProgressBar value={bm.progressPercent ?? 0} tone="mint" size="sm" label="Bookmark learning progress" />
                  </div>
                )}

                <div className="bookmark-card-footer">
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

      {projectBookmarks.length > 0 ? (
        <section className="bento-card" style={{ marginTop: '1rem' }}>
          <div className="bento-card-header">
            <h2 style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', margin: 0, fontSize: '1.1rem' }}>
              <FolderGit2 size={18} style={{ color: 'var(--color-lavender)' }} />
              AI Project Bookmarks ({projectBookmarks.length})
            </h2>
            <span className="badge badge-lavender">AI Project Lab</span>
          </div>
          <div className="bookmarks-grid" style={{ marginTop: '0.75rem' }}>
            {projectBookmarks.map((pb) => {
              const unavail = pb.availability !== 'Available';
              return (
                <article key={pb.id} className={`bookmark-card ${unavail ? 'bookmark-card-warning' : ''}`}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.4rem' }}>
                    <span className="badge badge-neutral">{pb.categoryName}</span>
                    <span className={`badge ${unavail ? 'badge-danger' : 'badge-success'}`}>
                      {pb.availability}
                    </span>
                  </div>
                  <h3 style={{ margin: '0.45rem 0 0.25rem', fontSize: '1rem' }}>{pb.title}</h3>
                  <div className="stat-subtext" style={{ textTransform: 'capitalize' }}>
                    {pb.difficulty} · ~{pb.estimatedHours}h
                  </div>
                  <div className="bookmark-card-footer" style={{ marginTop: '0.75rem' }}>
                    <span style={{ fontSize: '0.74rem', color: 'var(--color-text-muted)' }}>
                      Saved {new Date(pb.createdAtUtc).toLocaleDateString()}
                    </span>
                    <div style={{ display: 'flex', gap: '0.45rem' }}>
                      {!unavail ? (
                        <Link to={`/projects/${encodeURIComponent(pb.projectId)}`} className="btn btn-primary btn-sm">
                          <ExternalLink size={13} /> Open Project
                        </Link>
                      ) : null}
                      <button
                        type="button"
                        className="btn btn-secondary btn-sm"
                        disabled={busyId === pb.id}
                        onClick={() => {
                          setBusyId(pb.id);
                          void removeProjectBookmark(pb.projectId)
                            .then(() => {
                              setProjectBookmarks((prev) => prev.filter((x) => x.id !== pb.id));
                              setToastMsg('Project bookmark removed.');
                            })
                            .finally(() => setBusyId(null));
                        }}
                      >
                        <Trash2 size={13} /> Remove
                      </button>
                    </div>
                  </div>
                </article>
              );
            })}
          </div>
        </section>
      ) : null}

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
