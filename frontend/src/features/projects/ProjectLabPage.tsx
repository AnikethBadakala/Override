import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Bookmark, Clock, FolderGit2, Search, Sparkles, X } from 'lucide-react';
import {
  addProjectBookmark,
  fetchProjectCategories,
  fetchPublishedProjects,
  removeProjectBookmark,
} from './projectApi';
import type { ProjectCardItem, ProjectCategoryItem } from './projectTypes';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Toast } from '../../components/SharedUI';
import { ProjectConversionPromptModal } from './ProjectConversionPromptModal';

const DIFF_LABELS: Record<string, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};

const LANG_LABELS: Record<string, string> = {
  dotnet: 'C# / .NET',
  python: 'Python',
};

export function ProjectLabPage() {
  const [categories, setCategories] = useState<ProjectCategoryItem[]>([]);
  const [projects, setProjects] = useState<ProjectCardItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const [bookmarkBusyId, setBookmarkBusyId] = useState<string | null>(null);

  const [query, setQuery] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [difficulty, setDifficulty] = useState('');
  const [promptOpen, setPromptOpen] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    fetchProjectCategories(controller.signal)
      .then(setCategories)
      .catch(() => {});
    return () => controller.abort();
  }, []);

  const loadProjects = useCallback(
    async (signal?: AbortSignal) => {
      setLoading(true);
      setError(null);
      try {
        const res = await fetchPublishedProjects(
          {
            q: query.trim() || undefined,
            categoryId: categoryId || undefined,
            difficulty: difficulty || undefined,
            pageSize: 50,
          },
          signal,
        );
        setProjects(res.items);
      } catch (err) {
        if (!signal?.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to load AI Project Lab.');
        }
      } finally {
        if (!signal?.aborted) setLoading(false);
      }
    },
    [query, categoryId, difficulty],
  );

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadProjects(controller.signal), 180);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadProjects]);

  const handleToggleBookmark = async (proj: ProjectCardItem) => {
    if (bookmarkBusyId) return;
    setBookmarkBusyId(proj.id);
    try {
      if (proj.isBookmarked) {
        await removeProjectBookmark(proj.id);
        setProjects((prev) => prev.map((p) => (p.id === proj.id ? { ...p, isBookmarked: false } : p)));
        setToastMsg('Project bookmark removed.');
      } else {
        await addProjectBookmark(proj.id);
        setProjects((prev) => prev.map((p) => (p.id === proj.id ? { ...p, isBookmarked: true } : p)));
        setToastMsg('Project bookmarked.');
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update bookmark.');
    } finally {
      setBookmarkBusyId(null);
    }
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1 style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <FolderGit2 size={24} style={{ color: 'var(--color-lavender)' }} />
            AI Project Lab
          </h1>
          <p className="page-subtitle">
            Guided, hands-on AI engineering projects you build locally with C#/.NET or Python and React.
            No cloud execution or paid APIs required.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
          <button type="button" className="btn btn-secondary" onClick={() => setPromptOpen(true)}>
            <Sparkles size={15} /> Convert Existing Project
          </button>
          <span className="badge badge-lavender">
            Guide-Only · Local Development
          </span>
        </div>
      </header>

      <div className="bento-card filter-toolbar">
        <div className="search-control">
          <Search size={16} className="search-control-icon" aria-hidden="true" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="Search projects by title..."
            aria-label="Search projects by title"
            className="form-input"
          />
          {query ? (
            <button type="button" className="search-control-clear" onClick={() => setQuery('')} aria-label="Clear search">
              <X size={13} />
            </button>
          ) : null}
        </div>

        <select
          className="form-input"
          value={categoryId}
          onChange={(e) => setCategoryId(e.target.value)}
          aria-label="Filter by category"
        >
          <option value="">All Categories</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name} ({c.projectCount})
            </option>
          ))}
        </select>

        <select
          className="form-input"
          value={difficulty}
          onChange={(e) => setDifficulty(e.target.value)}
          aria-label="Filter by difficulty"
        >
          <option value="">All Difficulties</option>
          <option value="beginner">Beginner</option>
          <option value="intermediate">Intermediate</option>
          <option value="advanced">Advanced</option>
        </select>
      </div>

      {loading ? (
        <LoadingState label="Loading AI projects..." />
      ) : error ? (
        <ErrorState message={error} onRetry={() => void loadProjects()} />
      ) : projects.length === 0 ? (
        <EmptyState
          icon={<FolderGit2 size={24} />}
          title={query || categoryId || difficulty ? 'No projects match your filters' : 'No published AI projects yet'}
          description={
            query || categoryId || difficulty
              ? 'Try clearing your search or filters to browse all available projects.'
              : 'Administrators can import and publish dual-language projects from Admin → Project Management.'
          }
        />
      ) : (
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))',
            gap: '1rem',
          }}
        >
          {projects.map((p) => (
            <article
              key={p.id}
              className="bento-card"
              style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', justifyContent: 'space-between' }}
            >
              <div style={{ display: 'flex', flexDirection: 'column', gap: '0.55rem' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: '0.5rem' }}>
                  <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                    <span className="badge badge-neutral">{p.categoryName}</span>
                    <span className={`badge ${p.difficulty === 'beginner' ? 'badge-success' : p.difficulty === 'intermediate' ? 'badge-peach' : 'badge-lavender'}`}>
                      {DIFF_LABELS[p.difficulty] ?? p.difficulty}
                    </span>
                    {p.hasZeroCostPath ? <span className="badge badge-success">Zero-Cost Path</span> : null}
                  </div>
                  <button
                    type="button"
                    className={`btn btn-ghost btn-icon ${p.isBookmarked ? 'bookmarked' : ''}`}
                    disabled={bookmarkBusyId === p.id}
                    onClick={() => void handleToggleBookmark(p)}
                    aria-label={p.isBookmarked ? 'Remove project bookmark' : 'Bookmark project'}
                    title={p.isBookmarked ? 'Bookmarked' : 'Bookmark project'}
                  >
                    <Bookmark size={16} fill={p.isBookmarked ? 'currentColor' : 'none'} />
                  </button>
                </div>

                <h2 style={{ margin: 0, fontSize: '1.1rem' }}>{p.title}</h2>
                <p style={{ margin: 0, fontSize: '0.88rem', color: 'var(--color-text-secondary)', lineHeight: 1.5 }}>
                  {p.shortDescription}
                </p>

                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', fontSize: '0.8rem', color: 'var(--color-text-muted)' }}>
                  <span style={{ display: 'inline-flex', alignItems: 'center', gap: '0.25rem' }}>
                    <Clock size={13} /> ~{p.estimatedHours}h
                  </span>
                  <span>·</span>
                  <span>C#/.NET &amp; Python</span>
                  {p.selectedLanguage ? (
                    <>
                      <span>·</span>
                      <span className="badge badge-lavender" style={{ fontSize: '0.72rem' }}>
                        {LANG_LABELS[p.selectedLanguage] ?? p.selectedLanguage}
                      </span>
                    </>
                  ) : null}
                </div>

                {p.technologies.length > 0 ? (
                  <div style={{ display: 'flex', gap: '0.3rem', flexWrap: 'wrap' }}>
                    {p.technologies.slice(0, 5).map((tech) => (
                      <span key={tech} className="badge badge-neutral" style={{ fontSize: '0.74rem' }}>
                        {tech}
                      </span>
                    ))}
                  </div>
                ) : null}
              </div>

              <div style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem', marginTop: '0.4rem' }}>
                {p.progressStatus !== 'NotStarted' ? (
                  <div>
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.78rem', marginBottom: '0.25rem' }}>
                      <span>{p.progressStatus === 'Completed' ? 'Completed' : 'In Progress'}</span>
                      <span>{p.progressPercent}%</span>
                    </div>
                    <ProgressBar value={p.progressPercent} />
                  </div>
                ) : null}

                <Link to={`/projects/${encodeURIComponent(p.id)}`} className="btn btn-primary" style={{ justifyContent: 'center' }}>
                  {p.progressStatus === 'NotStarted' ? 'Start Project' : 'Continue Project'}
                </Link>
              </div>
            </article>
          ))}
        </div>
      )}

      <ProjectConversionPromptModal
        open={promptOpen}
        categories={categories}
        onClose={() => setPromptOpen(false)}
        onCopied={(msg) => setToastMsg(msg)}
      />

      {toastMsg ? <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
