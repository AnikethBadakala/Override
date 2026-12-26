import { useCallback, useEffect, useRef, useState, type ChangeEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Eye,
  FolderPlus,
  Pencil,
  Plus,
  Search,
  Send,
  Trash2,
  Upload,
} from 'lucide-react';
import { LoadingState, Modal, Toast } from '../../components/SharedUI';
import {
  createAdminReference,
  createAdminReferenceCategory,
  deleteAdminReference,
  deleteAdminReferenceCategory,
  fetchAdminReferenceCategories,
  fetchAdminReferenceDetail,
  fetchAdminReferences,
  setAdminReferenceStatus,
  updateAdminReference,
  validateAdminReferenceMarkdown,
} from '../references/referenceApi';
import { ReferenceMarkdownView } from '../references/ReferenceMarkdownView';
import type {
  ReferenceCategory,
  ReferenceDocumentStatus,
  ReferenceDocumentSummary,
  ReferenceValidationResult,
} from '../references/referenceTypes';
import '../references/references.css';

const MAX_MD_BYTES = 5 * 1024 * 1024;

export function ReferenceLibraryAdmin() {
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [docs, setDocs] = useState<ReferenceDocumentSummary[]>([]);
  const [categories, setCategories] = useState<ReferenceCategory[]>([]);
  const [loading, setLoading] = useState(true);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  // Filters
  const [search, setSearch] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');

  // Upload / Edit modal state
  const [editorOpen, setEditorOpen] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [description, setDescription] = useState('');
  const [tagsInput, setTagsInput] = useState('');
  const [fileName, setFileName] = useState<string | undefined>(undefined);
  const [markdownContent, setMarkdownContent] = useState<string | null>(null);
  const [validation, setValidation] = useState<ReferenceValidationResult | null>(null);
  const [editorError, setEditorError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [showPreviewInEditor, setShowPreviewInEditor] = useState(false);

  // Standalone preview modal
  const [previewOpen, setPreviewOpen] = useState(false);
  const [previewTitle, setPreviewTitle] = useState('');
  const [previewMarkdown, setPreviewMarkdown] = useState('');

  // Delete confirmation modal
  const [deleteTarget, setDeleteTarget] = useState<ReferenceDocumentSummary | null>(null);
  const [deleting, setDeleting] = useState(false);

  // Category modal
  const [catModalOpen, setCatModalOpen] = useState(false);
  const [newCatName, setNewCatName] = useState('');
  const [newCatDesc, setNewCatDesc] = useState('');
  const [catBusy, setCatBusy] = useState(false);

  const loadData = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const [docRes, catRes] = await Promise.all([
        fetchAdminReferences(
          {
            search: search.trim() || undefined,
            categoryId: categoryFilter || undefined,
            status: statusFilter || undefined,
            page: 1,
            pageSize: 100,
          },
          signal,
        ),
        fetchAdminReferenceCategories(signal),
      ]);
      setDocs(docRes.items);
      setCategories(catRes);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Unable to load reference documents.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [search, categoryFilter, statusFilter]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadData(controller.signal), 150);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadData]);

  const openCreate = () => {
    setEditingId(null);
    setTitle('');
    setCategoryId(categories[0]?.id ?? '');
    setDescription('');
    setTagsInput('');
    setFileName(undefined);
    setMarkdownContent(null);
    setValidation(null);
    setEditorError(null);
    setShowPreviewInEditor(false);
    setEditorOpen(true);
  };

  const openEdit = async (doc: ReferenceDocumentSummary) => {
    setEditingId(doc.id);
    setTitle(doc.title);
    setCategoryId(doc.categoryId);
    setDescription(doc.description ?? '');
    setTagsInput(doc.tags.join(', '));
    setFileName(doc.sourceFileName ?? undefined);
    setMarkdownContent(null); // Only sent if replaced
    setValidation(null);
    setEditorError(null);
    setShowPreviewInEditor(false);
    setEditorOpen(true);
  };

  const openDocPreview = async (doc: ReferenceDocumentSummary) => {
    try {
      const detail = await fetchAdminReferenceDetail(doc.id);
      setPreviewTitle(detail.title);
      setPreviewMarkdown(detail.markdownContent);
      setPreviewOpen(true);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to load document preview.');
    }
  };

  const handleFileChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;

    setEditorError(null);
    setValidation(null);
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
      const val = await validateAdminReferenceMarkdown(file.name, text);
      setValidation(val);
    } catch (err) {
      setEditorError(err instanceof Error ? err.message : 'Failed to read or validate file.');
    }
  };

  const handleSave = async (publishImmediately: boolean) => {
    setEditorError(null);
    if (!title.trim()) {
      setEditorError('Document title is required.');
      return;
    }
    if (!categoryId) {
      setEditorError('Please select or create a category first.');
      return;
    }
    if (!editingId && !markdownContent) {
      setEditorError('Please upload a Markdown (.md or .markdown) file.');
      return;
    }
    if (validation && !validation.isValid) {
      setEditorError('Please fix the Markdown validation errors before saving.');
      return;
    }

    const tags = tagsInput
      .split(',')
      .map((t) => t.trim())
      .filter(Boolean);

    setBusy(true);
    try {
      if (editingId) {
        await updateAdminReference(editingId, {
          title: title.trim(),
          categoryId,
          description: description.trim() || undefined,
          tags,
          markdownContent: markdownContent ?? undefined,
          sourceFileName: markdownContent !== null ? fileName : undefined,
        });
        setToastMsg(`Updated "${title.trim()}" (document identity preserved).`);
      } else {
        await createAdminReference({
          title: title.trim(),
          categoryId,
          description: description.trim() || undefined,
          tags,
          markdownContent: markdownContent!,
          sourceFileName: fileName,
          publishImmediately,
        });
        setToastMsg(
          publishImmediately
            ? `Uploaded and published "${title.trim()}".`
            : `Saved draft "${title.trim()}".`,
        );
      }
      setEditorOpen(false);
      void loadData();
    } catch (err) {
      setEditorError(err instanceof Error ? err.message : 'Unable to save reference document.');
    } finally {
      setBusy(false);
    }
  };

  const handleStatusChange = async (doc: ReferenceDocumentSummary, status: ReferenceDocumentStatus) => {
    try {
      await setAdminReferenceStatus(doc.id, status);
      setToastMsg(`"${doc.title}" is now ${status}.`);
      void loadData();
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Status update failed.');
    }
  };

  const handleConfirmDelete = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      await deleteAdminReference(deleteTarget.id);
      setToastMsg(`Deleted "${deleteTarget.title}".`);
      setDeleteTarget(null);
      void loadData();
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Delete failed.');
    } finally {
      setDeleting(false);
    }
  };

  const handleCreateCategory = async () => {
    if (!newCatName.trim()) return;
    setCatBusy(true);
    try {
      const created = await createAdminReferenceCategory({
        name: newCatName.trim(),
        description: newCatDesc.trim() || undefined,
        displayOrder: categories.length + 1,
      });
      setNewCatName('');
      setNewCatDesc('');
      setCategories((prev) => [...prev, created]);
      if (!categoryId) setCategoryId(created.id);
      setToastMsg(`Created category "${created.name}".`);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Failed to create category.');
    } finally {
      setCatBusy(false);
    }
  };

  const handleDeleteCategory = async (cat: ReferenceCategory) => {
    try {
      await deleteAdminReferenceCategory(cat.id);
      setCategories((prev) => prev.filter((c) => c.id !== cat.id));
      setToastMsg(`Deleted category "${cat.name}".`);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Cannot delete category.');
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
      <div className="bento-card" style={{ padding: '1.25rem' }}>
        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem', marginBottom: '1rem' }}>
          <div>
            <h2 style={{ margin: 0, fontSize: '1.1rem' }}>Reference Library Management</h2>
            <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
              Upload externally converted Markdown (.md / .markdown) documents verbatim.
              PDF/HTML conversion is performed externally; original PDFs/HTML are not stored.
            </p>
          </div>
          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button type="button" className="btn btn-secondary" onClick={() => setCatModalOpen(true)}>
              <FolderPlus size={15} /> Categories
            </button>
            <button type="button" className="btn btn-primary" onClick={openCreate}>
              <Plus size={15} /> Upload Markdown
            </button>
          </div>
        </div>

        {/* Filters */}
        <div className="ref-toolbar" style={{ marginBottom: '1rem' }}>
          <div className="ref-search-wrap">
            <Search size={15} className="ref-search-icon" aria-hidden="true" />
            <input
              type="search"
              className="form-input ref-search-input"
              placeholder="Search document titles..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          <select className="form-input" style={{ width: 'auto' }} value={categoryFilter} onChange={(e) => setCategoryFilter(e.target.value)}>
            <option value="">All Categories</option>
            {categories.map((c) => (
              <option key={c.id} value={c.id}>{c.name}</option>
            ))}
          </select>
          <select className="form-input" style={{ width: 'auto' }} value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
            <option value="">All Statuses</option>
            <option value="Draft">Draft</option>
            <option value="Published">Published</option>
            <option value="Unpublished">Unpublished</option>
          </select>
        </div>

        {loading ? (
          <LoadingState label="Loading reference documents..." />
        ) : docs.length === 0 ? (
          <p className="stat-subtext">No reference documents match the current filters.</p>
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Title</th>
                  <th>Category</th>
                  <th>Status</th>
                  <th>Size</th>
                  <th>Updated</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {docs.map((doc) => (
                  <tr key={doc.id}>
                    <td>
                      <div style={{ fontWeight: 600 }}>{doc.title}</div>
                      {doc.sourceFileName ? (
                        <div className="stat-subtext">{doc.sourceFileName}</div>
                      ) : null}
                    </td>
                    <td><span className="badge badge-neutral">{doc.categoryName}</span></td>
                    <td>
                      <span
                        className={`badge ${
                          doc.status === 'Published'
                            ? 'badge-success'
                            : doc.status === 'Draft'
                              ? 'badge-peach'
                              : 'badge-neutral'
                        }`}
                      >
                        {doc.status}
                      </span>
                    </td>
                    <td>{(doc.contentLengthBytes / 1024).toFixed(1)} KB</td>
                    <td>{new Date(doc.updatedAtUtc).toLocaleDateString()}</td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                        <button type="button" className="btn btn-ghost" onClick={() => void openDocPreview(doc)} title="Preview">
                          <Eye size={14} />
                        </button>
                        <button type="button" className="btn btn-ghost" onClick={() => void openEdit(doc)} title="Update document">
                          <Pencil size={14} />
                        </button>
                        {doc.status !== 'Published' ? (
                          <button type="button" className="btn btn-secondary" onClick={() => void handleStatusChange(doc, 'Published')}>
                            <Send size={13} /> Publish
                          </button>
                        ) : (
                          <button type="button" className="btn btn-ghost" onClick={() => void handleStatusChange(doc, 'Unpublished')}>
                            Unpublish
                          </button>
                        )}
                        <button type="button" className="btn btn-ghost" onClick={() => setDeleteTarget(doc)} title="Delete" style={{ color: 'var(--color-danger)' }}>
                          <Trash2 size={14} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Upload / Update Modal */}
      <Modal
        open={editorOpen}
        title={editingId ? 'Update Existing Reference Document' : 'Upload Reference Markdown'}
        onClose={() => setEditorOpen(false)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
          <div className="form-field">
            <label className="form-label">Document Title *</label>
            <input className="form-input" value={title} onChange={(e) => setTitle(e.target.value)} maxLength={250} placeholder="e.g. Entity Framework Core Reference Manual" />
          </div>

          <div className="form-field">
            <label className="form-label">Category *</label>
            <select className="form-input" value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
              <option value="">Select category...</option>
              {categories.map((c) => (
                <option key={c.id} value={c.id}>{c.name}</option>
              ))}
            </select>
          </div>

          <div className="form-field">
            <label className="form-label">Short Description</label>
            <textarea className="form-input" rows={2} value={description} onChange={(e) => setDescription(e.target.value)} maxLength={1000} />
          </div>

          <div className="form-field">
            <label className="form-label">Tags (comma-separated)</label>
            <input className="form-input" placeholder="ef-core, dotnet, sql" value={tagsInput} onChange={(e) => setTagsInput(e.target.value)} />
          </div>

          <div className="form-field">
            <label className="form-label">
              {editingId ? 'Replace Markdown File (optional)' : 'Markdown File (.md / .markdown, max 5 MB) *'}
            </label>
            <input ref={fileInputRef} type="file" accept=".md,.markdown,text/markdown" style={{ display: 'none' }} onChange={(e) => void handleFileChange(e)} />
            <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center', flexWrap: 'wrap' }}>
              <button type="button" className="btn btn-secondary" onClick={() => fileInputRef.current?.click()}>
                <Upload size={15} /> {fileName ? `Selected: ${fileName}` : 'Choose Markdown File'}
              </button>
              {markdownContent ? (
                <button type="button" className="btn btn-ghost" onClick={() => setShowPreviewInEditor((p) => !p)}>
                  <Eye size={15} /> {showPreviewInEditor ? 'Hide Preview' : 'Preview Rendered'}
                </button>
              ) : null}
            </div>
          </div>

          {validation ? (
            <div className={`validation-box ${validation.isValid ? 'validation-success' : 'validation-error'}`}>
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontWeight: 600 }}>
                {validation.isValid ? <CheckCircle2 size={15} /> : <AlertTriangle size={15} />}
                {validation.isValid
                  ? `Valid Markdown (${(validation.byteLength / 1024).toFixed(1)} KB, ${validation.lineCount} lines)`
                  : 'Validation failed'}
              </div>
              {validation.issues.length > 0 ? (
                <ul style={{ margin: '0.4rem 0 0 1.2rem', padding: 0 }}>
                  {validation.issues.map((i, idx) => (
                    <li key={`${i.code}-${idx}`}>
                      <strong>[{i.severity}] {i.code}:</strong> {i.message}
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          ) : null}

          {showPreviewInEditor && markdownContent ? (
            <div className="bento-card" style={{ padding: '1rem', maxHeight: '40vh', overflow: 'auto' }}>
              <ReferenceMarkdownView content={markdownContent} />
            </div>
          ) : null}

          {editorError ? (
            <div className="validation-box validation-error" role="alert">{editorError}</div>
          ) : null}

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button type="button" className="btn btn-ghost" onClick={() => setEditorOpen(false)}>Cancel</button>
            {editingId ? (
              <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void handleSave(false)}>
                Save Changes
              </button>
            ) : (
              <>
                <button type="button" className="btn btn-secondary" disabled={busy} onClick={() => void handleSave(false)}>
                  Save as Draft
                </button>
                <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void handleSave(true)}>
                  Save & Publish
                </button>
              </>
            )}
          </div>
        </div>
      </Modal>

      {/* Preview Modal */}
      <Modal open={previewOpen} title={`Preview: ${previewTitle}`} onClose={() => setPreviewOpen(false)}>
        <div style={{ maxHeight: '65vh', overflow: 'auto' }}>
          <ReferenceMarkdownView content={previewMarkdown} />
        </div>
      </Modal>

      {/* Delete Confirmation Modal */}
      <Modal open={Boolean(deleteTarget)} title="Delete Reference Document?" onClose={() => setDeleteTarget(null)}>
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <p style={{ margin: 0 }}>
            Permanently delete <strong>{deleteTarget?.title}</strong>? It will be removed from all listings,
            search results, and direct URLs. Unrelated content and learner data are unaffected.
          </p>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-ghost" onClick={() => setDeleteTarget(null)}>Cancel</button>
            <button type="button" className="btn btn-danger" disabled={deleting} onClick={() => void handleConfirmDelete()}>
              {deleting ? 'Deleting...' : 'Confirm Delete'}
            </button>
          </div>
        </div>
      </Modal>

      {/* Categories Modal */}
      <Modal open={catModalOpen} title="Manage Reference Categories" onClose={() => setCatModalOpen(false)}>
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <input className="form-input" style={{ flex: '1 1 160px' }} placeholder="New category name" value={newCatName} onChange={(e) => setNewCatName(e.target.value)} />
            <input className="form-input" style={{ flex: '2 1 200px' }} placeholder="Description (optional)" value={newCatDesc} onChange={(e) => setNewCatDesc(e.target.value)} />
            <button type="button" className="btn btn-primary" disabled={catBusy || !newCatName.trim()} onClick={() => void handleCreateCategory()}>
              Add
            </button>
          </div>

          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Documents</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {categories.map((c) => (
                  <tr key={c.id}>
                    <td style={{ fontWeight: 600 }}>{c.name}</td>
                    <td>{c.documentCount}</td>
                    <td>
                      <button
                        type="button"
                        className="btn btn-ghost"
                        disabled={c.documentCount > 0}
                        onClick={() => void handleDeleteCategory(c)}
                        title={c.documentCount > 0 ? 'Move or delete documents before removing category' : 'Delete category'}
                      >
                        <Trash2 size={14} />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </Modal>

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
