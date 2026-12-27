import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Bookmark,
  CheckCircle2,
  Clock,
  FolderOpen,
  Layers,
  Play,
  RefreshCw,
  Tag,
} from 'lucide-react';
import {
  addBookmark,
  fetchLibraryOverview,
  fetchLibraryTopics,
  removeBookmark,
} from '../../lib/api';
import type {
  DifficultyLevel,
  LibraryOverview,
  LibraryTopicCard,
  PagedResponse,
} from '../../types';
import { EmptyState, ErrorState, LoadingState } from '../../components/SharedUI';
import { ProgressBar } from '../../components/DashboardWidgets';
import { SearchBar } from '../../components/CatalogTree';
import '../../components/library/library.css';

const LEVEL_SHORT: Record<DifficultyLevel, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};

export function LibraryPage() {
  const [overview, setOverview] = useState<LibraryOverview | null>(null);
  const [topicsPage, setTopicsPage] = useState<PagedResponse<LibraryTopicCard> | null>(null);
  const [loading, setLoading] = useState(true);
  const [topicsLoading, setTopicsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Filters & search
  const [searchInput, setSearchInput] = useState('');
  const [activeSearch, setActiveSearch] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('');
  const [collectionFilter, setCollectionFilter] = useState('');
  const [tagFilter, setTagFilter] = useState('');
  const [sortOrder, setSortOrder] = useState<'order' | 'recent' | 'updated'>('order');
  const [page, setPage] = useState(1);

  const loadOverview = useCallback(async (signal?: AbortSignal) => {
    setError(null);
    try {
      const ov = await fetchLibraryOverview(signal);
      setOverview(ov);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load the Knowledge Library.');
      }
    }
  }, []);

  const loadTopics = useCallback(async (signal?: AbortSignal) => {
    setTopicsLoading(true);
    setError(null);
    try {
      const res = await fetchLibraryTopics(
        {
          q: activeSearch || undefined,
          categoryId: categoryFilter || undefined,
          collectionId: collectionFilter || undefined,
          tag: tagFilter || undefined,
          sort: sortOrder,
          page,
          pageSize: 24,
        },
        signal,
      );
      setTopicsPage(res);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load topics.');
      }
    } finally {
      if (!signal?.aborted) {
        setTopicsLoading(false);
        setLoading(false);
      }
    }
  }, [activeSearch, categoryFilter, collectionFilter, tagFilter, sortOrder, page]);

  useEffect(() => {
    const controller = new AbortController();
    void loadOverview(controller.signal);
    return () => controller.abort();
  }, [loadOverview]);

  useEffect(() => {
    const controller = new AbortController();
    void loadTopics(controller.signal);
    return () => controller.abort();
  }, [loadTopics]);

  // Debounce search input
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setActiveSearch(searchInput.trim());
      setPage(1);
    }, 280);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const selectedCategory = useMemo(
    () => overview?.categories.find((c) => c.id === categoryFilter) ?? null,
    [overview, categoryFilter],
  );

  const hasFilters = Boolean(
    activeSearch || categoryFilter || collectionFilter || tagFilter || sortOrder !== 'order',
  );

  const resetFilters = () => {
    setSearchInput('');
    setActiveSearch('');
    setCategoryFilter('');
    setCollectionFilter('');
    setTagFilter('');
    setSortOrder('order');
    setPage(1);
  };

  const handleToggleBookmark = (topic: LibraryTopicCard) => {
    const nextState = !topic.isBookmarked;
    setTopicsPage((prev) =>
      prev
        ? {
            ...prev,
            items: prev.items.map((t) => (t.id === topic.id ? { ...t, isBookmarked: nextState } : t)),
          }
        : prev,
    );
    const op = nextState ? addBookmark(topic.id) : removeBookmark(topic.id);
    op.catch(() => {
      setTopicsPage((prev) =>
        prev
          ? {
              ...prev,
              items: prev.items.map((t) =>
                t.id === topic.id ? { ...t, isBookmarked: !nextState } : t,
              ),
            }
          : prev,
      );
    });
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Knowledge Library</h1>
          <p className="page-subtitle">
            Explore independent, self-contained learning topics organized by category and optional collection.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
          <span className="badge badge-peach">
            <Layers size={13} />
            {overview
              ? `${overview.activePublishedTopics} published topic${overview.activePublishedTopics === 1 ? '' : 's'}`
              : 'Loading...'}
          </span>
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => {
              void loadOverview();
              void loadTopics();
            }}
            disabled={loading || topicsLoading}
          >
            <RefreshCw size={14} /> Refresh
          </button>
        </div>
      </header>

      {/* Active Category Cards */}
      {overview && overview.categories.length > 0 ? (
        <section
          aria-label="Categories"
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fill, minmax(220px, 1fr))',
            gap: '0.75rem',
          }}
        >
          {overview.categories.map((cat) => {
            const selected = categoryFilter === cat.id;
            return (
              <button
                key={cat.id}
                type="button"
                className="bento-card"
                onClick={() => {
                  setCategoryFilter(selected ? '' : cat.id);
                  setCollectionFilter('');
                  setPage(1);
                }}
                style={{
                  textAlign: 'left',
                  cursor: 'pointer',
                  padding: '0.95rem 1.05rem',
                  border: selected ? '2px solid var(--color-lavender)' : undefined,
                  display: 'flex',
                  flexDirection: 'column',
                  gap: '0.35rem',
                }}
              >
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                  <strong style={{ fontSize: '0.98rem' }}>{cat.name}</strong>
                  <span className="badge badge-lavender">{cat.topicCount}</span>
                </div>
                {cat.description ? (
                  <p className="stat-subtext" style={{ margin: 0 }}>{cat.description}</p>
                ) : null}
                <span className="stat-subtext">
                  {cat.collectionCount > 0
                    ? `${cat.collectionCount} collection${cat.collectionCount === 1 ? '' : 's'}`
                    : 'Direct topics'}
                </span>
              </button>
            );
          })}
        </section>
      ) : null}

      {/* Collection Navigation pills when a category is selected */}
      {selectedCategory && selectedCategory.collections.length > 0 ? (
        <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <span className="filter-label" style={{ marginRight: '0.25rem' }}>
            <FolderOpen size={13} style={{ verticalAlign: 'middle', marginRight: '0.2rem' }} />
            Collection:
          </span>
          <button
            type="button"
            className={`btn ${collectionFilter === '' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => {
              setCollectionFilter('');
              setPage(1);
            }}
          >
            All
          </button>
          <button
            type="button"
            className={`btn ${collectionFilter === '__none__' ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => {
              setCollectionFilter('__none__');
              setPage(1);
            }}
          >
            Uncategorized in {selectedCategory.name}
          </button>
          {selectedCategory.collections.map((col) => (
            <button
              key={col.id}
              type="button"
              className={`btn ${collectionFilter === col.id ? 'btn-primary' : 'btn-secondary'}`}
              onClick={() => {
                setCollectionFilter(col.id);
                setPage(1);
              }}
            >
              {col.name} ({col.topicCount})
            </button>
          ))}
        </div>
      ) : null}

      {/* Search & Filter Toolbar */}
      <div className="library-toolbar card-surface">
        <SearchBar value={searchInput} onChange={setSearchInput} />
        <div className="filter-controls">
          <label className="filter-group">
            <span className="filter-label">Category</span>
            <select
              className="input-field filter-select"
              value={categoryFilter}
              onChange={(e) => {
                setCategoryFilter(e.target.value);
                setCollectionFilter('');
                setPage(1);
              }}
            >
              <option value="">All categories</option>
              {overview?.categories.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name} ({c.topicCount})
                </option>
              ))}
            </select>
          </label>

          {overview && overview.availableTags.length > 0 ? (
            <label className="filter-group">
              <span className="filter-label">Tag</span>
              <select
                className="input-field filter-select"
                value={tagFilter}
                onChange={(e) => {
                  setTagFilter(e.target.value);
                  setPage(1);
                }}
              >
                <option value="">All tags</option>
                {overview.availableTags.map((t) => (
                  <option key={t} value={t}>
                    {t}
                  </option>
                ))}
              </select>
            </label>
          ) : null}

          <label className="filter-group">
            <span className="filter-label">Sort</span>
            <select
              className="input-field filter-select"
              value={sortOrder}
              onChange={(e) => {
                setSortOrder(e.target.value as 'order' | 'recent' | 'updated');
                setPage(1);
              }}
            >
              <option value="order">Library Order</option>
              <option value="recent">Recently Added</option>
              <option value="updated">Recently Updated</option>
            </select>
          </label>

          {hasFilters ? (
            <button type="button" className="btn btn-secondary" onClick={resetFilters}>
              Clear
            </button>
          ) : null}
        </div>
      </div>

      {/* Topic Cards Grid */}
      {loading ? (
        <LoadingState label="Loading Knowledge Library..." />
      ) : error ? (
        <ErrorState
          title="Unable to load Knowledge Library"
          message={error}
          onRetry={() => {
            void loadOverview();
            void loadTopics();
          }}
        />
      ) : !topicsPage || topicsPage.items.length === 0 ? (
        <EmptyState
          title={hasFilters ? 'No matching topics found' : 'No published topics yet'}
          description={
            hasFilters
              ? 'Try clearing or adjusting your search, category, collection, or tag filters.'
              : 'Administrators can create independent topics and import Content Schema V2.0 packages from the Admin screen.'
          }
          action={
            hasFilters ? (
              <button type="button" className="btn btn-secondary" onClick={resetFilters}>
                Reset filters
              </button>
            ) : undefined
          }
        />
      ) : (
        <>
          <div className="bento-card-header" style={{ padding: 0 }}>
            <span className="page-subtitle">
              Showing {topicsPage.items.length} of {topicsPage.totalCount} published topic{topicsPage.totalCount === 1 ? '' : 's'}
            </span>
          </div>

          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fill, minmax(310px, 1fr))',
              gap: '0.9rem',
            }}
          >
            {topicsPage.items.map((topic) => (
              <article key={topic.id} className="topic-card" style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-between', gap: '0.8rem' }}>
                <div>
                  <div className="topic-badges" style={{ marginBottom: '0.45rem' }}>
                    {topic.categoryName ? (
                      <span className="badge badge-lavender">
                        {topic.categoryName}
                        {topic.collectionName ? ` · ${topic.collectionName}` : ''}
                      </span>
                    ) : null}
                    <span
                      className={`badge ${
                        topic.isMastered
                          ? 'badge-success'
                          : topic.progressStatus === 'InProgress'
                            ? 'badge-peach'
                            : 'badge-neutral'
                      }`}
                    >
                      {topic.isMastered ? (
                        <>
                          <CheckCircle2 size={12} /> Mastered
                        </>
                      ) : topic.progressStatus === 'InProgress' ? (
                        'In Progress'
                      ) : (
                        'Available'
                      )}
                    </span>
                  </div>

                  <h4 style={{ marginBottom: '0.35rem' }}>{topic.title}</h4>
                  {topic.description ? <p style={{ margin: 0 }}>{topic.description}</p> : null}

                  <div className="topic-meta-row" style={{ marginTop: '0.6rem' }}>
                    {topic.estimatedMinutes ? (
                      <span className="topic-meta-item">
                        <Clock size={13} /> {topic.estimatedMinutes} min
                      </span>
                    ) : null}
                    {!topic.isUniversal && topic.availableLevels.length > 0 ? (
                      <span className="topic-meta-item">
                        {topic.availableLevels.map((l) => LEVEL_SHORT[l]).join(' · ')}
                      </span>
                    ) : null}
                  </div>

                  {topic.totalSections && topic.totalSections > 0 && (topic.completedSections ?? 0) > 0 ? (
                    <div style={{ marginTop: '0.6rem' }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.76rem', marginBottom: '0.25rem', color: 'var(--color-text-secondary)' }}>
                        <span>{topic.completedSections} of {topic.totalSections} sections</span>
                        <span className="tabular-nums">{topic.progressPercent ?? 0}%</span>
                      </div>
                      <ProgressBar
                        value={topic.progressPercent ?? 0}
                        tone={topic.isMastered ? 'success' : 'mint'}
                        size="sm"
                        label="Topic section progress"
                      />
                    </div>
                  ) : null}

                  {topic.tags.length > 0 ? (
                    <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.3rem', marginTop: '0.55rem' }}>
                      {topic.tags.slice(0, 6).map((t) => (
                        <button
                          key={t}
                          type="button"
                          className="badge badge-neutral"
                          style={{ border: 'none', cursor: 'pointer' }}
                          onClick={() => {
                            setTagFilter(t);
                            setPage(1);
                          }}
                        >
                          <Tag size={11} /> {t}
                        </button>
                      ))}
                    </div>
                  ) : null}
                </div>

                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                  <button
                    type="button"
                    className={`btn btn-ghost btn-icon ${topic.isBookmarked ? 'bookmarked' : ''}`}
                    onClick={() => handleToggleBookmark(topic)}
                    aria-label={topic.isBookmarked ? `Remove bookmark for ${topic.title}` : `Bookmark ${topic.title}`}
                    title={topic.isBookmarked ? 'Bookmarked' : 'Bookmark topic'}
                  >
                    <Bookmark size={17} fill={topic.isBookmarked ? 'currentColor' : 'none'} />
                  </button>

                  <Link to={`/workspace/${topic.id}`} className="btn btn-primary">
                    <Play size={14} /> {topic.progressStatus === 'InProgress' ? 'Continue' : 'Open Topic'}
                  </Link>
                </div>
              </article>
            ))}
          </div>

          {topicsPage.totalCount > topicsPage.pageSize ? (
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: '0.5rem' }}>
              <button
                type="button"
                className="btn btn-secondary"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                Previous
              </button>
              <span className="stat-subtext">
                Page {page} of {Math.ceil(topicsPage.totalCount / topicsPage.pageSize)}
              </span>
              <button
                type="button"
                className="btn btn-secondary"
                disabled={page * topicsPage.pageSize >= topicsPage.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                Next
              </button>
            </div>
          ) : null}
        </>
      )}
    </div>
  );
}
