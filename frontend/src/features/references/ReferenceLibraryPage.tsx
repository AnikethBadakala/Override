import { useCallback, useEffect, useRef, useState, type ChangeEvent } from 'react';
import { Link } from 'react-router-dom';
import {
  BookMarked,
  ExternalLink,
  FileText,
  Globe,
  Pencil,
  Plus,
  Search,
  Trash2,
  Upload,
} from 'lucide-react';
import { EmptyState, LoadingState, Modal, Toast } from '../../components/SharedUI';
import {
  createReference,
  deleteReference,
  fetchPublishedReferences,
  updateReference,
} from './referenceApi';
import type { ReferenceDocumentSummary, ReferenceType } from './referenceTypes';
import './references.css';

const MAX_MD_BYTES = 5 * 1024 * 1024;

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

function isSafeHttpUrl(url: string | null): url is string {
  if (!url) return false;
  try {
    const parsed = new URL(url);
    return parsed.protocol === 'http:' || parsed.protocol === 'https:';
  } catch {
    return false;
  }
}

export function ReferenceLibraryPage() {
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [docs, setDocs] = useState<ReferenceDocumentSummary[]>([]);
  const [totalCount, setTotalCount] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  const [search, setSearch] = useState('');
  const [typeFilter, setTypeFilter] = useState<'' | ReferenceType>('');

  // Add / Edit modal state
  const [editorOpen, setEditorOpen] = useState(false);
  const [editingDoc, setEditingDoc] = useState<ReferenceDocumentSummary | null>(null);
  const [refType, setRefType] = useState<ReferenceType>('markdown');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [externalUrl, setExternalUrl] = useState('');
  const [fileName, setFileName] = useState<string | undefined>(undefined);
  const [markdownContent, setMarkdownContent] = useState<string | null>(null);
  const [editorError, setEditorError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  // Delete confirmation modal
  const [deleteTarget, setDeleteTarget] = useState<ReferenceDocumentSummary | null>(null);
  const [deleting, setDeleting] = useState(false);

  const loadDocs = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const res = await fetchPublishedReferences(
        {
          search: search.trim() || undefined,
          type: typeFilter || undefined,
          sortBy: 'updated_desc',
          page: 1,
          pageSize: 80,
        },
        signal,
      );
      setDocs(res.items);
      setTotalCount(res.totalCount);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load references.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [search, typeFilter]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadDocs(controller.signal), 150);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadDocs]);

  const openAdd = () => {
    setEditingDoc(null);
    setRefType('markdown');
    setTitle('');
    setDescription('');
    setExternalUrl('');
    setFileName(undefined);
    setMarkdownContent(null);
    setEditorError(null);
    setEditorOpen(true);
  };

  const openEdit = (doc: ReferenceDocumentSummary) => {
    setEditingDoc(doc);
    setRefType(doc.referenceType === 'website' ? 'website' : 'markdown');
    setTitle(doc.title);
    setDescription(doc.description ?? '');
    setExternalUrl(doc.externalUrl ?? '');
    setFileName(doc.sourceFileName ?? undefined);
    setMarkdownContent(null);
    setEditorError(null);
    setEditorOpen(true);
  };

  const handleFileChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;

    setEditorError(null);
    const lower = file.name.toLowerCase();
    if (!lower.endsWith('.md') && !lower.endsWith('.markdown')) {
      setEditorError('Only Markdown files (.md or .markdown) are accepted.');
      return;
    }
    if (file.size > MAX_MD_BYTES) {
      setEditorError('Markdown file exceeds the 5 MB maximum size.');
      return;
    }

    try {
      const text = await file.text();
      setFileName(file.name);
      setMarkdownContent(text);
    } catch {
      setEditorError('Failed to read the selected Markdown file.');
    }
  };

  const handleSave = async () => {
    setEditorError(null);
    const trimmedTitle = title.trim();
    if (!trimmedTitle) {
      setEditorError('Title is required.');
      return;
    }

    if (refType === 'website') {
      const trimmedUrl = externalUrl.trim();
      if (!isSafeHttpUrl(trimmedUrl)) {
        setEditorError('Please enter a valid HTTP or HTTPS URL (e.g. https://example.com).');
        return;
      }
    } else if (!editingDoc && !markdownContent) {
      setEditorError('Please upload a Markdown (.md or .markdown) file.');
      return;
    }

    setSaving(true);
    try {
      if (editingDoc) {
        await updateReference(editingDoc.id, {
          title: trimmedTitle,
          description: description.trim() || undefined,
          externalUrl: refType === 'website' ? externalUrl.trim() : undefined,
          markdownContent: refType === 'markdown' ? (markdownContent ?? undefined) : undefined,
          sourceFileName: refType === 'markdown' && markdownContent !== null ? fileName : undefined,
        });
        setToastMsg(`Updated "${trimmedTitle}".`);
      } else {
        await createReference({
          title: trimmedTitle,
          referenceType: refType,
          description: description.trim() || undefined,
          externalUrl: refType === 'website' ? externalUrl.trim() : undefined,
          markdownContent: refType === 'markdown' ? (markdownContent ?? undefined) : undefined,
          sourceFileName: refType === 'markdown' ? fileName : undefined,
        });
        setToastMsg(`Added "${trimmedTitle}". It is now available to everyone.`);
      }
      setEditorOpen(false);
      void loadDocs();
    } catch (err) {
      setEditorError(err instanceof Error ? err.message : 'Unable to save reference.');
    } finally {
      setSaving(false);
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      await deleteReference(deleteTarget.id);
      setToastMsg(`Deleted "${deleteTarget.title}".`);
      setDeleteTarget(null);
      void loadDocs();
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to delete reference.');
    } finally {
      setDeleting(false);
    }
  };

  return (
    <div className="page-stack">
      <div className="page-header-row">
        <div>
          <h1 className="page-title" style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
            <BookMarked size={22} /> Reference Library
          </h1>
          <p className="page-subtitle">
            Shared Markdown documents and external website links contributed by members.
          </p>
        </div>
        <button type="button" className="btn btn-primary" onClick={openAdd}>
          <Plus size={16} /> Add Reference
        </button>
      </div>

      {/* Simple Search & Type Filter */}
      <div className="bento-card" style={{ padding: '0.9rem 1rem' }}>
        <div className="ref-toolbar">
          <div className="ref-search-wrap">
            <Search size={16} className="ref-search-icon" aria-hidden="true" />
            <input
              type="search"
              className="form-input ref-search-input"
              placeholder="Search titles, descriptions, links, or Markdown content..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              aria-label="Search references"
            />
          </div>

          <select
            className="form-input"
            style={{ width: 'auto', minWidth: 150 }}
            value={typeFilter}
            onChange={(e) => setTypeFilter(e.target.value as '' | ReferenceType)}
            aria-label="Filter by reference type"
          >
            <option value="">All Types</option>
            <option value="markdown">Markdown</option>
            <option value="website">Website Link</option>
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
          title="No references found"
          description={
            search || typeFilter
              ? 'Try clearing your search or type filter to view all references.'
              : 'Add a Markdown document or external website link to share with the team.'
          }
          action={
            <button type="button" className="btn btn-primary" onClick={openAdd}>
              <Plus size={15} /> Add Reference
            </button>
          }
        />
      ) : (
        <>
          <p className="stat-subtext" style={{ margin: 0 }}>
            Showing {docs.length} of {totalCount} reference{totalCount === 1 ? '' : 's'}
          </p>
          <div className="ref-card-grid">
            {docs.map((doc) => {
              const isWebsite = doc.referenceType === 'website';
              const safeUrl = isSafeHttpUrl(doc.externalUrl) ? doc.externalUrl : null;
              return (
                <article key={doc.id} className="bento-card ref-card">
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                    <span className={`badge ${isWebsite ? 'badge-sky' : 'badge-lavender'}`}>
                      {isWebsite ? <Globe size={12} /> : <FileText size={12} />}
                      {isWebsite ? 'Website' : 'Markdown'}
                    </span>
                    {!isWebsite ? (
                      <span className="stat-subtext">{formatBytes(doc.contentLengthBytes)}</span>
                    ) : null}
                  </div>

                  <h2 className="ref-card-title">{doc.title}</h2>
                  {doc.description ? <p className="ref-card-desc">{doc.description}</p> : null}
                  {isWebsite && safeUrl ? (
                    <div
                      className="stat-subtext"
                      style={{
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap',
                        fontSize: '0.78rem',
                      }}
                      title={safeUrl}
                    >
                      {safeUrl}
                    </div>
                  ) : null}

                  <div className="stat-subtext" style={{ fontSize: '0.78rem' }}>
                    {doc.uploadedByDisplayName ? `Added by ${doc.uploadedByDisplayName} · ` : ''}
                    Updated {new Date(doc.updatedAtUtc).toLocaleDateString()}
                  </div>

                  <div className="ref-card-footer">
                    <div style={{ display: 'flex', gap: '0.35rem', alignItems: 'center' }}>
                      {doc.canEdit ? (
                        <button
                          type="button"
                          className="btn btn-ghost"
                          onClick={() => openEdit(doc)}
                          aria-label={`Edit ${doc.title}`}
                          title="Edit"
                        >
                          <Pencil size={14} /> Edit
                        </button>
                      ) : null}
                      {doc.canDelete ? (
                        <button
                          type="button"
                          className="btn btn-ghost"
                          onClick={() => setDeleteTarget(doc)}
                          aria-label={`Delete ${doc.title}`}
                          title="Delete"
                          style={{ color: 'var(--color-danger)' }}
                        >
                          <Trash2 size={14} /> Delete
                        </button>
                      ) : null}
                    </div>

                    {isWebsite && safeUrl ? (
                      <a
                        href={safeUrl}
                        target="_blank"
                        rel="noopener noreferrer"
                        className="btn btn-primary"
                      >
                        Open Link <ExternalLink size={14} />
                      </a>
                    ) : (
                      <Link to={`/references/${doc.id}`} className="btn btn-primary">
                        Open
                      </Link>
                    )}
                  </div>
                </article>
              );
            })}
          </div>
        </>
      )}

      {/* Add / Edit Reference Modal */}
      <Modal
        open={editorOpen}
        title={editingDoc ? 'Edit Reference' : 'Add Reference'}
        onClose={() => setEditorOpen(false)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          {!editingDoc ? (
            <div className="form-field">
              <label className="form-label">Reference Type *</label>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.5rem' }}>
                <button
                  type="button"
                  className={`btn ${refType === 'markdown' ? 'btn-primary' : 'btn-secondary'}`}
                  onClick={() => {
                    setRefType('markdown');
                    setEditorError(null);
                  }}
                >
                  <FileText size={15} /> Markdown Document
                </button>
                <button
                  type="button"
                  className={`btn ${refType === 'website' ? 'btn-primary' : 'btn-secondary'}`}
                  onClick={() => {
                    setRefType('website');
                    setEditorError(null);
                  }}
                >
                  <Globe size={15} /> External Website
                </button>
              </div>
            </div>
          ) : null}

          <div className="form-field">
            <label className="form-label" htmlFor="ref-title">Title *</label>
            <input
              id="ref-title"
              className="form-input"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              maxLength={250}
              placeholder={
                refType === 'website'
                  ? 'e.g. Microsoft EF Core Documentation'
                  : 'e.g. PostgreSQL Indexing Cheat Sheet'
              }
            />
          </div>

          {refType === 'website' ? (
            <div className="form-field">
              <label className="form-label" htmlFor="ref-url">URL (HTTP or HTTPS) *</label>
              <input
                id="ref-url"
                type="url"
                className="form-input"
                value={externalUrl}
                onChange={(e) => setExternalUrl(e.target.value)}
                maxLength={2048}
                placeholder="https://learn.microsoft.com/en-us/ef/core/"
              />
            </div>
          ) : (
            <div className="form-field">
              <label className="form-label">
                {editingDoc
                  ? 'Replace Markdown File (optional)'
                  : 'Markdown File (.md / .markdown, max 5 MB) *'}
              </label>
              <input
                ref={fileInputRef}
                type="file"
                accept=".md,.markdown,text/markdown"
                style={{ display: 'none' }}
                onChange={(e) => void handleFileChange(e)}
              />
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => fileInputRef.current?.click()}
                style={{ alignSelf: 'flex-start' }}
              >
                <Upload size={15} /> {fileName ? `Selected: ${fileName}` : 'Choose Markdown File'}
              </button>
            </div>
          )}

          <div className="form-field">
            <label className="form-label" htmlFor="ref-desc">Description (optional)</label>
            <textarea
              id="ref-desc"
              className="form-input"
              rows={2}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              maxLength={1000}
              placeholder="Brief note about what this reference covers..."
            />
          </div>

          {editorError ? (
            <div className="validation-box validation-error" role="alert">
              {editorError}
            </div>
          ) : null}

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-ghost" onClick={() => setEditorOpen(false)}>
              Cancel
            </button>
            <button type="button" className="btn btn-primary" disabled={saving} onClick={() => void handleSave()}>
              {saving ? 'Saving...' : editingDoc ? 'Save Changes' : 'Add Reference'}
            </button>
          </div>
        </div>
      </Modal>

      {/* Delete Confirmation Modal */}
      <Modal
        open={Boolean(deleteTarget)}
        title="Delete Reference?"
        onClose={() => setDeleteTarget(null)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <p style={{ margin: 0 }}>
            Permanently delete <strong>{deleteTarget?.title}</strong>? It will be removed for everyone.
          </p>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-ghost" onClick={() => setDeleteTarget(null)}>
              Cancel
            </button>
            <button
              type="button"
              className="btn btn-danger"
              disabled={deleting}
              onClick={() => void handleConfirmDelete()}
            >
              {deleting ? 'Deleting...' : 'Delete'}
            </button>
          </div>
        </div>
      </Modal>

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
