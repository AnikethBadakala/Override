import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Bookmark,
  ChevronDown,
  ChevronRight,
  Clock,
  FolderOpen,
  Info,
  Layers,
  Lock,
  Play,
  RefreshCw,
} from 'lucide-react';
import {
  addBookmark,
  fetchBookmarks,
  fetchCatalogStats,
  fetchCatalogTracks,
  fetchModuleTopics,
  fetchTopicDetail,
  fetchTopicSubtopics,
  fetchTrackModules,
  removeBookmark,
  searchCatalog,
} from '../../lib/api';
import type {
  ApiCatalogModule,
  ApiCatalogSubtopic,
  ApiCatalogTopic,
  ApiCatalogTopicDetail,
  ApiCatalogTrack,
  AvailabilityStatus,
  LearnerCatalogStats,
  PagedResponse,
} from '../../types';
import { EmptyState, ErrorState, LoadingState, Modal } from '../../components/SharedUI';
import { SearchBar } from '../../components/CatalogTree';
import '../../components/library/library.css';

const TRACK_ACCENTS = ['lavender', 'peach', 'mint', 'sky', 'amber', 'coral'] as const;

export function LibraryPage() {
  const [stats, setStats] = useState<LearnerCatalogStats | null>(null);
  const [tracks, setTracks] = useState<ApiCatalogTrack[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // Filters & search
  const [searchInput, setSearchInput] = useState('');
  const [activeSearch, setActiveSearch] = useState('');
  const [trackFilter, setTrackFilter] = useState('');
  const [moduleFilter, setModuleFilter] = useState('');
  const [availabilityFilter, setAvailabilityFilter] = useState<AvailabilityStatus | 'all'>('all');
  const [filterModules, setFilterModules] = useState<ApiCatalogModule[]>([]);

  // Search results state
  const [searchResults, setSearchResults] = useState<PagedResponse<ApiCatalogTopic> | null>(null);
  const [searchLoading, setSearchLoading] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [searchPage, setSearchPage] = useState(1);

  // Lazy tree expansion state
  const [expandedTracks, setExpandedTracks] = useState<Set<string>>(new Set());
  const [expandedModules, setExpandedModules] = useState<Set<string>>(new Set());
  const [expandedTopics, setExpandedTopics] = useState<Set<string>>(new Set());

  const [modulesByTrack, setModulesByTrack] = useState<Record<string, PagedResponse<ApiCatalogModule>>>({});
  const [topicsByModule, setTopicsByModule] = useState<Record<string, PagedResponse<ApiCatalogTopic>>>({});
  const [subtopicsByTopic, setSubtopicsByTopic] = useState<Record<string, PagedResponse<ApiCatalogSubtopic>>>({});
  const [loadingNodes, setLoadingNodes] = useState<Set<string>>(new Set());

  // Topic detail modal
  const [detailTopic, setDetailTopic] = useState<ApiCatalogTopicDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailOpen, setDetailOpen] = useState(false);

  const [bookmarkedIds, setBookmarkedIds] = useState<Set<string>>(new Set());

  const isFilteredMode =
    activeSearch.trim().length > 0 ||
    trackFilter !== '' ||
    moduleFilter !== '' ||
    availabilityFilter !== 'all';

  const loadInitial = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const [statsRes, tracksRes, bookmarksRes] = await Promise.all([
        fetchCatalogStats(signal),
        fetchCatalogTracks(signal),
        fetchBookmarks(signal).catch(() => []),
      ]);
      setStats(statsRes);
      setTracks(tracksRes);
      setBookmarkedIds(new Set(bookmarksRes.map((b) => b.topicId)));
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load the catalog.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadInitial(controller.signal);
    return () => controller.abort();
  }, [loadInitial]);

  // Debounce search input
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setActiveSearch(searchInput.trim());
      setSearchPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  // Load modules for the module dropdown when a track filter is selected
  useEffect(() => {
    setModuleFilter('');
    if (!trackFilter) {
      setFilterModules([]);
      return;
    }
    const controller = new AbortController();
    fetchTrackModules(trackFilter, 1, 100, controller.signal)
      .then((res) => setFilterModules(res.items))
      .catch(() => {
        if (!controller.signal.aborted) setFilterModules([]);
      });
    return () => controller.abort();
  }, [trackFilter]);

  // Execute server-side search whenever filters or page change
  useEffect(() => {
    if (!isFilteredMode) {
      setSearchResults(null);
      setSearchError(null);
      return;
    }
    const controller = new AbortController();
    setSearchLoading(true);
    setSearchError(null);
    searchCatalog(
      {
        q: activeSearch || undefined,
        trackId: trackFilter || undefined,
        moduleId: moduleFilter || undefined,
        availability: availabilityFilter === 'all' ? undefined : availabilityFilter,
        page: searchPage,
        pageSize: 20,
      },
      controller.signal,
    )
      .then((res) => setSearchResults(res))
      .catch((err) => {
        if (!controller.signal.aborted) {
          setSearchError(err instanceof Error ? err.message : 'Search failed.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setSearchLoading(false);
      });
    return () => controller.abort();
  }, [isFilteredMode, activeSearch, trackFilter, moduleFilter, availabilityFilter, searchPage]);

  const setNodeBusy = (id: string, busy: boolean) => {
    setLoadingNodes((prev) => {
      const next = new Set(prev);
      if (busy) next.add(id);
      else next.delete(id);
      return next;
    });
  };

  const loadMoreModules = async (trackId: string, page: number) => {
    setNodeBusy(`track:${trackId}`, true);
    try {
      const res = await fetchTrackModules(trackId, page, 25);
      setModulesByTrack((prev) => {
        const existing = page > 1 ? prev[trackId]?.items ?? [] : [];
        return {
          ...prev,
          [trackId]: {
            ...res,
            items: [...existing, ...res.items],
          },
        };
      });
    } finally {
      setNodeBusy(`track:${trackId}`, false);
    }
  };

  const loadMoreTopics = async (moduleId: string, page: number) => {
    setNodeBusy(`mod:${moduleId}`, true);
    try {
      const res = await fetchModuleTopics(moduleId, { page, pageSize: 25 });
      setTopicsByModule((prev) => {
        const existing = page > 1 ? prev[moduleId]?.items ?? [] : [];
        return {
          ...prev,
          [moduleId]: {
            ...res,
            items: [...existing, ...res.items],
          },
        };
      });
    } finally {
      setNodeBusy(`mod:${moduleId}`, false);
    }
  };

  const loadMoreSubtopics = async (topicId: string, page: number) => {
    setNodeBusy(`topic:${topicId}`, true);
    try {
      const res = await fetchTopicSubtopics(topicId, page, 50);
      setSubtopicsByTopic((prev) => {
        const existing = page > 1 ? prev[topicId]?.items ?? [] : [];
        return {
          ...prev,
          [topicId]: {
            ...res,
            items: [...existing, ...res.items],
          },
        };
      });
    } finally {
      setNodeBusy(`topic:${topicId}`, false);
    }
  };

  const toggleTrack = (trackId: string) => {
    setExpandedTracks((prev) => {
      const next = new Set(prev);
      if (next.has(trackId)) {
        next.delete(trackId);
      } else {
        next.add(trackId);
        if (!modulesByTrack[trackId]) {
          void loadMoreModules(trackId, 1);
        }
      }
      return next;
    });
  };

  const toggleModule = (moduleId: string) => {
    setExpandedModules((prev) => {
      const next = new Set(prev);
      if (next.has(moduleId)) {
        next.delete(moduleId);
      } else {
        next.add(moduleId);
        if (!topicsByModule[moduleId]) {
          void loadMoreTopics(moduleId, 1);
        }
      }
      return next;
    });
  };

  const toggleTopic = (topicId: string) => {
    setExpandedTopics((prev) => {
      const next = new Set(prev);
      if (next.has(topicId)) {
        next.delete(topicId);
      } else {
        next.add(topicId);
        if (!subtopicsByTopic[topicId]) {
          void loadMoreSubtopics(topicId, 1);
        }
      }
      return next;
    });
  };

  const handleToggleBookmark = (topicId: string) => {
    const currentlyBookmarked = bookmarkedIds.has(topicId);
    setBookmarkedIds((prev) => {
      const next = new Set(prev);
      if (currentlyBookmarked) next.delete(topicId);
      else next.add(topicId);
      return next;
    });
    const op = currentlyBookmarked ? removeBookmark(topicId) : addBookmark(topicId);
    op.catch(() => {
      setBookmarkedIds((prev) => {
        const next = new Set(prev);
        if (currentlyBookmarked) next.add(topicId);
        else next.delete(topicId);
        return next;
      });
    });
  };

  const openTopicDetail = async (topicId: string) => {
    setDetailOpen(true);
    setDetailLoading(true);
    setDetailTopic(null);
    try {
      const detail = await fetchTopicDetail(topicId);
      setDetailTopic(detail);
    } catch {
      setDetailTopic(null);
    } finally {
      setDetailLoading(false);
    }
  };

  const resetFilters = () => {
    setSearchInput('');
    setActiveSearch('');
    setTrackFilter('');
    setModuleFilter('');
    setAvailabilityFilter('all');
    setSearchPage(1);
  };

  const renderTopicCard = (topic: ApiCatalogTopic, showBreadcrumb = false) => {
    const isAvailable = topic.availability === 'Available';
    const isExpanded = expandedTopics.has(topic.id);
    const isBookmarked = bookmarkedIds.has(topic.id);
    const subPage = subtopicsByTopic[topic.id];
    const isLoadingSubs = loadingNodes.has(`topic:${topic.id}`);

    return (
      <article key={topic.id} className="topic-card">
        <div className="topic-card-main">
          <div className="topic-card-left">
            <div className="topic-badges">
              <span className="topic-seq">{topic.sequence}</span>
              <span className={`badge ${isAvailable ? 'badge-success' : 'badge-neutral'}`}>
                {isAvailable ? 'Available' : 'Coming Soon'}
              </span>
              {showBreadcrumb && topic.trackName ? (
                <span className="badge badge-lavender">
                  {topic.trackName}
                  {topic.moduleName ? ` · ${topic.moduleName}` : ''}
                </span>
              ) : null}
            </div>

            <h4>{topic.name}</h4>
            {topic.learningObjectives ? <p>{topic.learningObjectives}</p> : null}

            <div className="topic-meta-row">
              {isAvailable && topic.estimatedMinutes ? (
                <span className="topic-meta-item">
                  <Clock size={13} /> {topic.estimatedMinutes} min
                </span>
              ) : null}
              {isAvailable && topic.availableLevels.length > 0 ? (
                <span className="topic-meta-item">
                  Levels: {topic.availableLevels.join(', ')}
                </span>
              ) : null}
              <span className="topic-meta-item">
                {topic.subtopicCount} subtopic{topic.subtopicCount === 1 ? '' : 's'}
              </span>
              {topic.prerequisiteNames.length > 0 ? (
                <span className="topic-meta-item">
                  <Lock size={13} /> Prereq: {topic.prerequisiteNames.join(', ')}
                </span>
              ) : null}
            </div>
          </div>

          <div className="topic-card-actions">
            <button
              type="button"
              className="btn btn-ghost btn-icon"
              onClick={() => void openTopicDetail(topic.id)}
              aria-label={`View details for ${topic.name}`}
              title="Topic details"
            >
              <Info size={16} />
            </button>
            <button
              type="button"
              className={`btn btn-ghost btn-icon ${isBookmarked ? 'bookmarked' : ''}`}
              onClick={() => handleToggleBookmark(topic.id)}
              aria-label={isBookmarked ? `Remove bookmark for ${topic.name}` : `Bookmark ${topic.name}`}
              title={isBookmarked ? 'Bookmarked' : 'Bookmark topic'}
            >
              <Bookmark size={17} fill={isBookmarked ? 'currentColor' : 'none'} />
            </button>

            {isAvailable ? (
              <Link to={`/workspace/${topic.id}`} className="btn btn-primary">
                <Play size={14} /> Start
              </Link>
            ) : (
              <button type="button" className="btn btn-secondary" disabled>
                Coming Soon
              </button>
            )}
          </div>
        </div>

        {topic.subtopicCount > 0 ? (
          <div className="topic-subtopics-wrap">
            <button
              type="button"
              className="subtopics-toggle"
              onClick={() => toggleTopic(topic.id)}
              aria-expanded={isExpanded}
            >
              {isExpanded ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
              <span>
                {topic.subtopicCount} subtopic{topic.subtopicCount === 1 ? '' : 's'}
              </span>
            </button>

            {isExpanded ? (
              <div style={{ marginTop: '0.5rem' }}>
                {isLoadingSubs && !subPage ? (
                  <p className="stat-subtext">Loading subtopics...</p>
                ) : subPage ? (
                  <>
                    <ul className="subtopics-list">
                      {subPage.items.map((sub) => (
                        <li key={sub.id} className="subtopic-row">
                          <span className="subtopic-seq">{sub.sequence}</span>
                          <span className="subtopic-name">{sub.name}</span>
                          {sub.coveredByLesson ? (
                            <span className="badge badge-lavender">Covered in lesson</span>
                          ) : null}
                        </li>
                      ))}
                    </ul>
                    {subPage.items.length < subPage.totalCount ? (
                      <button
                        type="button"
                        className="btn btn-secondary"
                        style={{ marginTop: '0.6rem' }}
                        disabled={isLoadingSubs}
                        onClick={() => void loadMoreSubtopics(topic.id, subPage.page + 1)}
                      >
                        {isLoadingSubs
                          ? 'Loading...'
                          : `Load more (${subPage.items.length} of ${subPage.totalCount})`}
                      </button>
                    ) : null}
                  </>
                ) : null}
              </div>
            ) : null}
          </div>
        ) : null}
      </article>
    );
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Library</h1>
          <p className="page-subtitle">
            Browse the knowledge catalog: Track &gt; Module &gt; Topic &gt; Subtopic.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
          <span className="badge badge-peach">
            <Layers size={13} />
            {stats ? `${stats.availableLessons} published lesson${stats.availableLessons === 1 ? '' : 's'}` : 'Loading...'}
          </span>
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => void loadInitial()}
            disabled={loading}
          >
            <RefreshCw size={14} /> Refresh
          </button>
        </div>
      </header>

      {stats ? (
        <div className="catalog-banner">
          <strong>Catalog Inventory:</strong>
          <span>
            {stats.tracks.toLocaleString()} Tracks · {stats.modules.toLocaleString()} Modules ·{' '}
            {stats.topics.toLocaleString()} Topics · {stats.subtopics.toLocaleString()} Subtopics
          </span>
          <span className="badge badge-neutral">
            {stats.availableLessons.toLocaleString()} available ·{' '}
            {Math.max(0, stats.topics - stats.availableLessons).toLocaleString()} coming soon
          </span>
        </div>
      ) : null}

      <div className="library-toolbar card-surface">
        <SearchBar value={searchInput} onChange={setSearchInput} />
        <div className="filter-controls">
          <label className="filter-group">
            <span className="filter-label">Track</span>
            <select
              className="input-field filter-select"
              value={trackFilter}
              onChange={(e) => {
                setTrackFilter(e.target.value);
                setSearchPage(1);
              }}
            >
              <option value="">All tracks</option>
              {tracks.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.sequence} · {t.name}
                </option>
              ))}
            </select>
          </label>

          {trackFilter ? (
            <label className="filter-group">
              <span className="filter-label">Module</span>
              <select
                className="input-field filter-select"
                value={moduleFilter}
                onChange={(e) => {
                  setModuleFilter(e.target.value);
                  setSearchPage(1);
                }}
              >
                <option value="">All modules</option>
                {filterModules.map((m) => (
                  <option key={m.id} value={m.id}>
                    {m.sequence} · {m.name}
                  </option>
                ))}
              </select>
            </label>
          ) : null}

          <label className="filter-group">
            <span className="filter-label">Availability</span>
            <select
              className="input-field filter-select"
              value={availabilityFilter}
              onChange={(e) => {
                setAvailabilityFilter(e.target.value as AvailabilityStatus | 'all');
                setSearchPage(1);
              }}
            >
              <option value="all">All statuses</option>
              <option value="Available">Available</option>
              <option value="Coming Soon">Coming Soon</option>
            </select>
          </label>
        </div>
      </div>

      {loading ? (
        <LoadingState label="Loading knowledge catalog..." />
      ) : error ? (
        <ErrorState
          title="Unable to load catalog"
          message={error}
          onRetry={() => void loadInitial()}
        />
      ) : tracks.length === 0 ? (
        <EmptyState
          title="Catalog not imported yet"
          description="No learning tracks are currently in the database. An administrator can import the master catalog CSV from the Admin screen."
        />
      ) : isFilteredMode ? (
        <div className="topic-tree">
          {searchLoading ? (
            <LoadingState label="Searching catalog..." />
          ) : searchError ? (
            <ErrorState title="Search failed" message={searchError} />
          ) : !searchResults || searchResults.items.length === 0 ? (
            <EmptyState
              title="No matching topics found"
              description="Try adjusting your search query, track, module, or availability filters."
              action={
                <button type="button" className="btn btn-secondary" onClick={resetFilters}>
                  Reset filters
                </button>
              }
            />
          ) : (
            <>
              <div className="bento-card-header">
                <span className="page-subtitle">
                  Showing {searchResults.items.length} of {searchResults.totalCount.toLocaleString()} matching topic{searchResults.totalCount === 1 ? '' : 's'}
                </span>
                <button type="button" className="btn btn-secondary" onClick={resetFilters}>
                  Clear filters
                </button>
              </div>
              {searchResults.items.map((topic) => renderTopicCard(topic, true))}
              {searchResults.totalCount > searchResults.pageSize ? (
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: '0.5rem' }}>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={searchPage <= 1}
                    onClick={() => setSearchPage((p) => Math.max(1, p - 1))}
                  >
                    Previous
                  </button>
                  <span className="stat-subtext">
                    Page {searchPage} of {Math.ceil(searchResults.totalCount / searchResults.pageSize)}
                  </span>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={searchPage * searchResults.pageSize >= searchResults.totalCount}
                    onClick={() => setSearchPage((p) => p + 1)}
                  >
                    Next
                  </button>
                </div>
              ) : null}
            </>
          )}
        </div>
      ) : (
        <div className="topic-tree">
          {tracks.map((track, trackIdx) => {
            const isTrackOpen = expandedTracks.has(track.id);
            const accent = TRACK_ACCENTS[trackIdx % TRACK_ACCENTS.length];
            const modPage = modulesByTrack[track.id];
            const isLoadingMods = loadingNodes.has(`track:${track.id}`);

            return (
              <section key={track.id} className="tree-track card-surface">
                <button
                  type="button"
                  className="tree-track-header"
                  onClick={() => toggleTrack(track.id)}
                  aria-expanded={isTrackOpen}
                >
                  <div className="tree-track-title">
                    <span className={`track-seq-badge seq-${accent}`}>{track.sequence}</span>
                    <div>
                      <h3>{track.name}</h3>
                      <p>
                        {track.moduleCount} module{track.moduleCount === 1 ? '' : 's'} ·{' '}
                        {track.topicCount.toLocaleString()} topic{track.topicCount === 1 ? '' : 's'}
                      </p>
                    </div>
                  </div>
                  <div className="tree-track-right">
                    <span className={`badge ${track.availableTopicCount > 0 ? 'badge-success' : 'badge-neutral'}`}>
                      {track.availableTopicCount > 0
                        ? `${track.availableTopicCount} available`
                        : 'Coming Soon'}
                    </span>
                    {isTrackOpen ? <ChevronDown size={18} /> : <ChevronRight size={18} />}
                  </div>
                </button>

                {isTrackOpen ? (
                  <div className="tree-track-body">
                    {isLoadingMods && !modPage ? (
                      <p className="tree-empty-note">Loading modules...</p>
                    ) : !modPage || modPage.items.length === 0 ? (
                      <p className="tree-empty-note">No modules found in this track.</p>
                    ) : (
                      <>
                        {modPage.items.map((mod) => {
                          const isModOpen = expandedModules.has(mod.id);
                          const topicPage = topicsByModule[mod.id];
                          const isLoadingTopics = loadingNodes.has(`mod:${mod.id}`);
                          return (
                            <div key={mod.id} className="tree-module">
                              <button
                                type="button"
                                className="tree-module-header"
                                onClick={() => toggleModule(mod.id)}
                                aria-expanded={isModOpen}
                              >
                                <FolderOpen size={16} className="tree-module-icon" />
                                <span className="tree-module-seq">{mod.sequence}</span>
                                <strong>{mod.name}</strong>
                                {mod.availableTopicCount > 0 ? (
                                  <span className="badge badge-success" style={{ marginLeft: '0.4rem' }}>
                                    {mod.availableTopicCount} available
                                  </span>
                                ) : null}
                                <span className="tree-module-count">
                                  {mod.topicCount} topic{mod.topicCount === 1 ? '' : 's'}
                                </span>
                                {isModOpen ? <ChevronDown size={16} /> : <ChevronRight size={16} />}
                              </button>

                              {isModOpen ? (
                                <div className="tree-module-body">
                                  {mod.prerequisiteNames.length > 0 ? (
                                    <p className="stat-subtext">
                                      <Lock size={12} style={{ verticalAlign: 'middle', marginRight: '0.25rem' }} />
                                      Module prerequisites: {mod.prerequisiteNames.join(', ')}
                                    </p>
                                  ) : null}

                                  {isLoadingTopics && !topicPage ? (
                                    <p className="stat-subtext">Loading topics...</p>
                                  ) : !topicPage || topicPage.items.length === 0 ? (
                                    <p className="stat-subtext">No topics found in this module.</p>
                                  ) : (
                                    <>
                                      {topicPage.items.map((topic) => renderTopicCard(topic, false))}
                                      {topicPage.items.length < topicPage.totalCount ? (
                                        <button
                                          type="button"
                                          className="btn btn-secondary"
                                          disabled={isLoadingTopics}
                                          onClick={() => void loadMoreTopics(mod.id, topicPage.page + 1)}
                                        >
                                          {isLoadingTopics
                                            ? 'Loading...'
                                            : `Load more topics (${topicPage.items.length} of ${topicPage.totalCount})`}
                                        </button>
                                      ) : null}
                                    </>
                                  )}
                                </div>
                              ) : null}
                            </div>
                          );
                        })}

                        {modPage.items.length < modPage.totalCount ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={isLoadingMods}
                            onClick={() => void loadMoreModules(track.id, modPage.page + 1)}
                          >
                            {isLoadingMods
                              ? 'Loading...'
                              : `Load more modules (${modPage.items.length} of ${modPage.totalCount})`}
                          </button>
                        ) : null}
                      </>
                    )}
                  </div>
                ) : null}
              </section>
            );
          })}
        </div>
      )}

      <Modal
        open={detailOpen}
        title={detailTopic ? detailTopic.name : 'Topic Details'}
        onClose={() => setDetailOpen(false)}
      >
        {detailLoading ? (
          <LoadingState label="Loading topic details..." />
        ) : !detailTopic ? (
          <p className="page-subtitle">Unable to load topic details.</p>
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
            <div className="topic-badges">
              <span className="topic-seq">{detailTopic.sequence}</span>
              <span className={`badge ${detailTopic.availability === 'Available' ? 'badge-success' : 'badge-neutral'}`}>
                {detailTopic.availability}
              </span>
              {detailTopic.publishedRevision ? (
                <span className="badge badge-lavender">Rev {detailTopic.publishedRevision}</span>
              ) : null}
            </div>

            {detailTopic.trackName || detailTopic.moduleName ? (
              <p className="page-subtitle">
                {detailTopic.trackName}
                {detailTopic.moduleName ? ` › ${detailTopic.moduleName}` : ''}
              </p>
            ) : null}

            {detailTopic.learningObjectives ? (
              <div>
                <strong>Learning Objectives</strong>
                <p className="page-subtitle">{detailTopic.learningObjectives}</p>
              </div>
            ) : null}

            <div className="topic-meta-row">
              <span>{detailTopic.subtopicCount} subtopic{detailTopic.subtopicCount === 1 ? '' : 's'}</span>
              {detailTopic.estimatedMinutes ? <span>{detailTopic.estimatedMinutes} min</span> : null}
              {detailTopic.availableLevels.length > 0 ? (
                <span>Levels: {detailTopic.availableLevels.join(', ')}</span>
              ) : null}
            </div>

            {detailTopic.prerequisites.length > 0 ? (
              <div>
                <strong>Prerequisites</strong>
                <ul className="validation-list" style={{ marginTop: '0.35rem' }}>
                  {detailTopic.prerequisites.map((p) => (
                    <li key={`${p.nodeType}-${p.name}`}>
                      {p.name} ({p.nodeType})
                    </li>
                  ))}
                </ul>
              </div>
            ) : null}

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem', marginTop: '0.5rem' }}>
              <button type="button" className="btn btn-secondary" onClick={() => setDetailOpen(false)}>
                Close
              </button>
              {detailTopic.availability === 'Available' ? (
                <Link
                  to={`/workspace/${detailTopic.id}`}
                  className="btn btn-primary"
                  onClick={() => setDetailOpen(false)}
                >
                  <Play size={14} /> Open Lesson
                </Link>
              ) : null}
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
