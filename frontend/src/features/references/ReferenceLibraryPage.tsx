import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { BookMarked, FileText, Search } from 'lucide-react';
import { EmptyState, LoadingState } from '../../components/SharedUI';
import {
  fetchPublishedReferences,
  fetchReferenceCategories,
  fetchReferenceTags,
} from './referenceApi';
import type { ReferenceCategory, ReferenceDocumentSummary } from './referenceTypes';
import './references.css';

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export function ReferenceLibraryPage() {
  const [categories, setCategories] = useState<ReferenceCategory[]>([]);
  const [tags, setTags] = useState<string[]>([]);
  const [docs, setDocs] = useState<ReferenceDocumentSummary[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [search, setSearch] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [selectedTag, setSelectedTag] = useState('');
  const [sortBy, setSortBy] = useState<'updated_desc' | 'title_asc' | 'title_desc'>('updated_desc');

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      fetchReferenceCategories(controller.signal),
      fetchReferenceTags(controller.signal),
    ])
      .then(([cats, t]) => {
        setCategories(cats);
        setTags(t);
      })
      .catch(() => {
        // non-fatal for filters
      });
    return () => controller.abort();
  }, []);

  const loadDocs = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetchPublishedReferences(
        {
          search: search.trim() || undefined,
          categoryId: categoryId || undefined,
          tag: selectedTag || undefined,
          sortBy,
          page: 1,
          pageSize: 60,
        },
        signal,
      );
      setDocs(res.items);
      setTotalCount(res.totalCount);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load reference documents.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [search, categoryId, selectedTag, sortBy]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadDocs(controller.signal), 150);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadDocs]);

  return (
    <div className="page-stack">
      <div className="page-header-row">
        <div>
          <h1 className="page-title" style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <BookMarked size={22} /> Reference Library
          </h1>
          <p className="page-subtitle">
            Read-only original Markdown reference materials uploaded by administrators.
            Independent from Knowledge Library courses, progress tracking, and AI Project Lab.
          </p>
        </div>
      </div>

      {/* Filters */}
      <div className="bento-card" style={{ padding: '1rem' }}>
        <div className="ref-toolbar">
          <div className="ref-search-wrap">
            <Search size={16} className="ref-search-icon" aria-hidden="true" />
            <input
              type="search"
              className="form-input ref-search-input"
              placeholder="Search titles, descriptions, categories, or tags..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              aria-label="Search reference documents"
            />
          </div>

          <select
            className="form-input"
            style={{ width: 'auto', minWidth: 170 }}
            value={categoryId}
            onChange={(e) => setCategoryId(e.target.value)}
            aria-label="Filter by category"
          >
            <option value="">All Categories</option>
            {categories.map((c) => (
              <option key={c.id} value={c.id}>
                {c.name} ({c.documentCount})
              </option>
            ))}
          </select>

          <select
            className="form-input"
            style={{ width: 'auto', minWidth: 140 }}
            value={selectedTag}
            onChange={(e) => setSelectedTag(e.target.value)}
            aria-label="Filter by tag"
          >
            <option value="">All Tags</option>
            {tags.map((t) => (
              <option key={t} value={t}>
                #{t}
              </option>
            ))}
          </select>

          <select
            className="form-input"
            style={{ width: 'auto', minWidth: 160 }}
            value={sortBy}
            onChange={(e) => setSortBy(e.target.value as 'updated_desc' | 'title_asc' | 'title_desc')}
            aria-label="Sort documents"
          >
            <option value="updated_desc">Recently Updated</option>
            <option value="title_asc">Title (A–Z)</option>
            <option value="title_desc">Title (Z–A)</option>
          </select>
        </div>
      </div>

      {loading ? (
        <LoadingState label="Loading reference library..." />
      ) : error ? (
        <div className="validation-box validation-error" role="alert">
          {error}
        </div>
      ) : docs.length === 0 ? (
        <EmptyState
          icon={<FileText size={28} />}
          title="No reference documents found"
          description={
            search || categoryId || selectedTag
              ? 'Try clearing your search or filters to see all published reference documents.'
              : 'Administrators have not published any Markdown reference documents yet.'
          }
        />
      ) : (
        <>
          <p className="stat-subtext" style={{ margin: 0 }}>
            Showing {docs.length} of {totalCount} published reference document{totalCount === 1 ? '' : 's'}
          </p>
          <div className="ref-card-grid">
            {docs.map((doc) => (
              <article key={doc.id} className="bento-card ref-card">
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                  <span className="badge badge-neutral">{doc.categoryName}</span>
                  <span className="badge badge-lavender" title="Markdown document">
                    <FileText size={12} /> Markdown
                  </span>
                </div>

                <h2 className="ref-card-title">{doc.title}</h2>
                {doc.description ? <p className="ref-card-desc">{doc.description}</p> : null}

                {doc.tags.length > 0 ? (
                  <div className="ref-tag-row">
                    {doc.tags.slice(0, 6).map((tag) => (
                      <span key={tag} className="ref-tag-chip">#{tag}</span>
                    ))}
                  </div>
                ) : null}

                <div className="ref-card-footer">
                  <span className="stat-subtext">
                    Updated {new Date(doc.updatedAtUtc).toLocaleDateString()} · {formatBytes(doc.contentLengthBytes)}
                  </span>
                  <Link to={`/references/${doc.id}`} className="btn btn-primary">
                    Open Document
                  </Link>
                </div>
              </article>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
