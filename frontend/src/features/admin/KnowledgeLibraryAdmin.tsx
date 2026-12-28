import { useCallback, useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import {
  AlertTriangle,
  Archive,
  ArchiveRestore,
  ArrowDown,
  ArrowUp,
  Copy,
  Download,
  Edit3,
  FileJson,
  FolderPlus,
  Plus,
  RefreshCw,
} from 'lucide-react';
import {
  archiveAdminCategory,
  archiveAdminCollection,
  archiveAdminTopic,
  authorizeKnowledgeStorageUpload,
  cancelKnowledgeStorageUpload,
  createAdminCategory,
  createAdminCollection,
  createAdminTopic,
  fetchAdminCategories,
  fetchAdminCollections,
  fetchAdminTopics,
  fetchStorageUploadConfig,
  importNewTopicsFromStorageV2,
  importNewTopicsV2,
  importTopicRevisionFromStorageV2,
  importTopicRevisionV2,
  reorderAdminCategories,
  reorderAdminCollections,
  reorderAdminTopics,
  updateAdminCategory,
  updateAdminCollection,
  updateAdminTopic,
  uploadFileToSignedUrl,
  validateKnowledgeStorageUploads,
  validateLessonFilesV2,
  type StorageUploadConfig,
} from '../../lib/api';
import type {
  AdminCategoryItem,
  AdminCollectionItem,
  AdminTopicItem,
  BulkLessonImportResponse,
  LessonImportOutcomeItem,
  V2LessonValidationItem,
} from '../../types';
import { EmptyState, LoadingState } from '../../components/SharedUI';

type NotifyFn = (msg: string) => void;

function statusBadge(status: string): string {
  switch (status) {
    case 'Succeeded':
    case 'Available':
      return 'badge-success';
    case 'NoOp':
      return 'badge-lavender';
    case 'Conflict':
    case 'Failed':
      return 'badge-danger';
    default:
      return 'badge-peach';
  }
}

export function CategoriesCollectionsPanel({ onNotify }: { onNotify: NotifyFn }) {
  const [categories, setCategories] = useState<AdminCategoryItem[]>([]);
  const [collections, setCollections] = useState<AdminCollectionItem[]>([]);
  const [includeArchived, setIncludeArchived] = useState(false);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);

  // Category form
  const [catName, setCatName] = useState('');
  const [catDesc, setCatDesc] = useState('');
  const [editingCatId, setEditingCatId] = useState<string | null>(null);

  // Collection form
  const [colCategoryId, setColCategoryId] = useState('');
  const [colName, setColName] = useState('');
  const [colDesc, setColDesc] = useState('');
  const [editingColId, setEditingColId] = useState<string | null>(null);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [cats, cols] = await Promise.all([
        fetchAdminCategories(includeArchived),
        fetchAdminCollections({ includeArchived }),
      ]);
      setCategories(cats);
      setCollections(cols);
      if (!colCategoryId && cats.length > 0) {
        const firstActive = cats.find((c) => !c.isArchived) ?? cats[0];
        setColCategoryId(firstActive.id);
      }
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load categories and collections.');
    } finally {
      setLoading(false);
    }
  }, [includeArchived, colCategoryId, onNotify]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const handleSaveCategory = async (e: FormEvent) => {
    e.preventDefault();
    if (!catName.trim()) return;
    setBusy(true);
    try {
      if (editingCatId) {
        await updateAdminCategory(editingCatId, { name: catName.trim(), description: catDesc.trim() || null });
        onNotify('Category updated.');
      } else {
        await createAdminCategory({ name: catName.trim(), description: catDesc.trim() || null });
        onNotify('Category created.');
      }
      setCatName('');
      setCatDesc('');
      setEditingCatId(null);
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to save category.');
    } finally {
      setBusy(false);
    }
  };

  const handleSaveCollection = async (e: FormEvent) => {
    e.preventDefault();
    if (!colCategoryId || !colName.trim()) return;
    setBusy(true);
    try {
      if (editingColId) {
        await updateAdminCollection(editingColId, {
          categoryId: colCategoryId,
          name: colName.trim(),
          description: colDesc.trim() || null,
        });
        onNotify('Collection updated.');
      } else {
        await createAdminCollection({
          categoryId: colCategoryId,
          name: colName.trim(),
          description: colDesc.trim() || null,
        });
        onNotify('Collection created.');
      }
      setColName('');
      setColDesc('');
      setEditingColId(null);
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to save collection.');
    } finally {
      setBusy(false);
    }
  };

  const moveCategory = async (idx: number, delta: number) => {
    const next = [...categories];
    const targetIdx = idx + delta;
    if (targetIdx < 0 || targetIdx >= next.length) return;
    [next[idx], next[targetIdx]] = [next[targetIdx], next[idx]];
    setCategories(next);
    try {
      await reorderAdminCategories(next.map((c) => c.id));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to reorder categories.');
      await loadData();
    }
  };

  const moveCollection = async (idx: number, delta: number) => {
    const next = [...collections];
    const targetIdx = idx + delta;
    if (targetIdx < 0 || targetIdx >= next.length) return;
    [next[idx], next[targetIdx]] = [next[targetIdx], next[idx]];
    setCollections(next);
    try {
      await reorderAdminCollections(next.map((c) => c.id));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to reorder collections.');
      await loadData();
    }
  };

  const toggleArchiveCategory = async (cat: AdminCategoryItem) => {
    const nextArchived = !cat.isArchived;
    let confirm = false;
    if (nextArchived && cat.topicCount > 0) {
      confirm = window.confirm(
        `Archive category "${cat.name}"? It has ${cat.topicCount} associated topic(s). Topics will NOT be deleted.`,
      );
      if (!confirm) return;
    }
    try {
      await archiveAdminCategory(cat.id, nextArchived, confirm);
      onNotify(nextArchived ? `Category "${cat.name}" archived.` : `Category "${cat.name}" restored.`);
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to update category archive status.');
    }
  };

  const toggleArchiveCollection = async (col: AdminCollectionItem) => {
    const nextArchived = !col.isArchived;
    let confirm = false;
    if (nextArchived && col.topicCount > 0) {
      confirm = window.confirm(
        `Archive collection "${col.name}"? It has ${col.topicCount} associated topic(s). Topics will NOT be deleted.`,
      );
      if (!confirm) return;
    }
    try {
      await archiveAdminCollection(col.id, nextArchived, confirm);
      onNotify(nextArchived ? `Collection "${col.name}" archived.` : `Collection "${col.name}" restored.`);
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to update collection archive status.');
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <section className="bento-card">
        <div className="bento-card-header">
          <h2>Categories</h2>
          <div style={{ display: 'flex', gap: '0.6rem', alignItems: 'center' }}>
            <label style={{ display: 'flex', gap: '0.35rem', alignItems: 'center', fontSize: '0.84rem' }}>
              <input
                type="checkbox"
                checked={includeArchived}
                onChange={(e) => setIncludeArchived(e.target.checked)}
              />
              Show archived
            </label>
            <button type="button" className="btn btn-secondary" onClick={() => void loadData()}>
              <RefreshCw size={14} /> Refresh
            </button>
          </div>
        </div>

        <form className="admin-create-form" onSubmit={(e) => void handleSaveCategory(e)}>
          <div className="admin-form-field">
            <label htmlFor="cat-name">{editingCatId ? 'Edit Category Name' : 'New Category Name'}</label>
            <input
              id="cat-name"
              type="text"
              required
              value={catName}
              onChange={(e) => setCatName(e.target.value)}
              placeholder="e.g. System Design, Security, Artificial Intelligence"
              disabled={busy}
            />
          </div>
          <div className="admin-form-field">
            <label htmlFor="cat-desc">Description (optional)</label>
            <input
              id="cat-desc"
              type="text"
              value={catDesc}
              onChange={(e) => setCatDesc(e.target.value)}
              placeholder="Short organizational summary"
              disabled={busy}
            />
          </div>
          <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'flex-end' }}>
            <button type="submit" className="btn btn-primary" disabled={busy}>
              <Plus size={14} /> {editingCatId ? 'Save' : 'Add Category'}
            </button>
            {editingCatId ? (
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => {
                  setEditingCatId(null);
                  setCatName('');
                  setCatDesc('');
                }}
              >
                Cancel
              </button>
            ) : null}
          </div>
        </form>

        {loading ? (
          <LoadingState label="Loading categories..." />
        ) : categories.length === 0 ? (
          <EmptyState
            title="No active categories yet"
            description="Create a category above to organize your independent learning topics."
          />
        ) : (
          <div className="data-table-wrap" style={{ marginTop: '0.85rem' }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Collections</th>
                  <th>Topics</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {categories.map((cat, idx) => (
                  <tr key={cat.id}>
                    <td>
                      <strong>{cat.name}</strong>
                      {cat.description ? <div className="stat-subtext">{cat.description}</div> : null}
                    </td>
                    <td>{cat.collectionCount}</td>
                    <td>{cat.topicCount}</td>
                    <td>
                      <span className={`badge ${cat.isArchived ? 'badge-neutral' : 'badge-success'}`}>
                        {cat.isArchived ? 'Archived' : 'Active'}
                      </span>
                    </td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                        <button type="button" className="btn btn-ghost btn-icon" disabled={idx === 0} onClick={() => void moveCategory(idx, -1)} aria-label="Move up">
                          <ArrowUp size={14} />
                        </button>
                        <button type="button" className="btn btn-ghost btn-icon" disabled={idx === categories.length - 1} onClick={() => void moveCategory(idx, 1)} aria-label="Move down">
                          <ArrowDown size={14} />
                        </button>
                        <button
                          type="button"
                          className="btn btn-secondary"
                          onClick={() => {
                            setEditingCatId(cat.id);
                            setCatName(cat.name);
                            setCatDesc(cat.description ?? '');
                          }}
                        >
                          <Edit3 size={13} /> Edit
                        </button>
                        <button type="button" className="btn btn-secondary" onClick={() => void toggleArchiveCategory(cat)}>
                          {cat.isArchived ? <ArchiveRestore size={13} /> : <Archive size={13} />}
                          {cat.isArchived ? 'Restore' : 'Archive'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="bento-card">
        <div className="bento-card-header">
          <h2>Collections (Optional Sub-groups)</h2>
          <span className="badge badge-neutral">Topics may skip collections</span>
        </div>

        <form className="admin-create-form" onSubmit={(e) => void handleSaveCollection(e)}>
          <div className="admin-form-field">
            <label htmlFor="col-cat">Category</label>
            <select
              id="col-cat"
              required
              value={colCategoryId}
              onChange={(e) => setColCategoryId(e.target.value)}
              disabled={busy || categories.length === 0}
            >
              <option value="">Select category</option>
              {categories.filter((c) => !c.isArchived).map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          </div>
          <div className="admin-form-field">
            <label htmlFor="col-name">{editingColId ? 'Edit Collection Name' : 'New Collection Name'}</label>
            <input
              id="col-name"
              type="text"
              required
              value={colName}
              onChange={(e) => setColName(e.target.value)}
              placeholder="e.g. Authentication, Scalability"
              disabled={busy}
            />
          </div>
          <div className="admin-form-field">
            <label htmlFor="col-desc">Description (optional)</label>
            <input
              id="col-desc"
              type="text"
              value={colDesc}
              onChange={(e) => setColDesc(e.target.value)}
              placeholder="Short collection summary"
              disabled={busy}
            />
          </div>
          <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'flex-end' }}>
            <button type="submit" className="btn btn-primary" disabled={busy || !colCategoryId}>
              <FolderPlus size={14} /> {editingColId ? 'Save' : 'Add Collection'}
            </button>
            {editingColId ? (
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => {
                  setEditingColId(null);
                  setColName('');
                  setColDesc('');
                }}
              >
                Cancel
              </button>
            ) : null}
          </div>
        </form>

        {collections.length === 0 ? (
          <EmptyState
            title="No collections yet"
            description="Collections are optional. Add one above or place topics directly inside a category."
          />
        ) : (
          <div className="data-table-wrap" style={{ marginTop: '0.85rem' }}>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Collection</th>
                  <th>Category</th>
                  <th>Topics</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {collections.map((col, idx) => (
                  <tr key={col.id}>
                    <td>
                      <strong>{col.name}</strong>
                      {col.description ? <div className="stat-subtext">{col.description}</div> : null}
                    </td>
                    <td>{col.categoryName ?? '—'}</td>
                    <td>{col.topicCount}</td>
                    <td>
                      <span className={`badge ${col.isArchived ? 'badge-neutral' : 'badge-success'}`}>
                        {col.isArchived ? 'Archived' : 'Active'}
                      </span>
                    </td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                        <button type="button" className="btn btn-ghost btn-icon" disabled={idx === 0} onClick={() => void moveCollection(idx, -1)} aria-label="Move up">
                          <ArrowUp size={14} />
                        </button>
                        <button type="button" className="btn btn-ghost btn-icon" disabled={idx === collections.length - 1} onClick={() => void moveCollection(idx, 1)} aria-label="Move down">
                          <ArrowDown size={14} />
                        </button>
                        <button
                          type="button"
                          className="btn btn-secondary"
                          onClick={() => {
                            setEditingColId(col.id);
                            setColCategoryId(col.categoryId);
                            setColName(col.name);
                            setColDesc(col.description ?? '');
                          }}
                        >
                          <Edit3 size={13} /> Edit / Move
                        </button>
                        <button type="button" className="btn btn-secondary" onClick={() => void toggleArchiveCollection(col)}>
                          {col.isArchived ? <ArchiveRestore size={13} /> : <Archive size={13} />}
                          {col.isArchived ? 'Restore' : 'Archive'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}

export function IndependentTopicsPanel({ onNotify }: { onNotify: NotifyFn }) {
  const [categories, setCategories] = useState<AdminCategoryItem[]>([]);
  const [collections, setCollections] = useState<AdminCollectionItem[]>([]);
  const [topics, setTopics] = useState<AdminTopicItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);

  const [search, setSearch] = useState('');
  const [filterCatId, setFilterCatId] = useState('');
  const [includeArchived, setIncludeArchived] = useState(false);

  // Create/Edit form
  const [editingId, setEditingId] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [collectionId, setCollectionId] = useState('');
  const [tagsInput, setTagsInput] = useState('');

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [cats, cols, topicRes] = await Promise.all([
        fetchAdminCategories(false),
        fetchAdminCollections({ includeArchived: false }),
        fetchAdminTopics({
          search: search.trim() || undefined,
          categoryId: filterCatId || undefined,
          includeArchived,
          pageSize: 100,
        }),
      ]);
      setCategories(cats);
      setCollections(cols);
      setTopics(topicRes.items);
      if (!categoryId && cats.length > 0) {
        setCategoryId(cats[0].id);
      }
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load independent topics.');
    } finally {
      setLoading(false);
    }
  }, [search, filterCatId, includeArchived, categoryId, onNotify]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const filteredCols = useMemo(
    () => collections.filter((c) => c.categoryId === categoryId),
    [collections, categoryId],
  );

  const handleSave = async (e: FormEvent) => {
    e.preventDefault();
    if (!title.trim() || !categoryId) return;
    setBusy(true);
    const tags = tagsInput
      .split(',')
      .map((t) => t.trim())
      .filter(Boolean);
    try {
      if (editingId) {
        await updateAdminTopic(editingId, {
          categoryId,
          collectionId: collectionId || null,
          title: title.trim(),
          description: description.trim() || null,
          tags,
        });
        onNotify('Topic updated.');
      } else {
        const res = await createAdminTopic({
          categoryId,
          collectionId: collectionId || null,
          title: title.trim(),
          description: description.trim() || null,
          tags,
        });
        onNotify(res.duplicateWarning ?? `Created independent topic "${res.topic.title}".`);
      }
      setEditingId(null);
      setTitle('');
      setDescription('');
      setCollectionId('');
      setTagsInput('');
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to save topic.');
    } finally {
      setBusy(false);
    }
  };

  const moveTopic = async (idx: number, delta: number) => {
    const next = [...topics];
    const targetIdx = idx + delta;
    if (targetIdx < 0 || targetIdx >= next.length) return;
    [next[idx], next[targetIdx]] = [next[targetIdx], next[idx]];
    setTopics(next);
    try {
      await reorderAdminTopics(next.map((t) => t.id));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to reorder topics.');
      await loadData();
    }
  };

  const toggleArchive = async (topic: AdminTopicItem) => {
    try {
      await archiveAdminTopic(topic.id, !topic.isArchived);
      onNotify(!topic.isArchived ? `Archived "${topic.title}".` : `Restored "${topic.title}".`);
      await loadData();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to update topic status.');
    }
  };

  return (
    <section className="bento-card">
      <div className="bento-card-header">
        <h2>Independent Topics</h2>
        <span className="badge badge-lavender">No catalog ID required</span>
      </div>

      <form className="admin-create-form" onSubmit={(e) => void handleSave(e)}>
        <div className="admin-form-field">
          <label htmlFor="topic-title">{editingId ? 'Edit Title' : 'Topic Title'}</label>
          <input
            id="topic-title"
            type="text"
            required
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            placeholder="e.g. Load Balancing"
            disabled={busy}
          />
        </div>
        <div className="admin-form-field">
          <label htmlFor="topic-cat">Category</label>
          <select
            id="topic-cat"
            required
            value={categoryId}
            onChange={(e) => {
              setCategoryId(e.target.value);
              setCollectionId('');
            }}
            disabled={busy || categories.length === 0}
          >
            <option value="">Select category</option>
            {categories.map((c) => (
              <option key={c.id} value={c.id}>{c.name}</option>
            ))}
          </select>
        </div>
        <div className="admin-form-field">
          <label htmlFor="topic-col">Collection (optional)</label>
          <select
            id="topic-col"
            value={collectionId}
            onChange={(e) => setCollectionId(e.target.value)}
            disabled={busy || !categoryId}
          >
            <option value="">None (direct in category)</option>
            {filteredCols.map((c) => (
              <option key={c.id} value={c.id}>{c.name}</option>
            ))}
          </select>
        </div>
        <div className="admin-form-field">
          <label htmlFor="topic-desc">Description</label>
          <input
            id="topic-desc"
            type="text"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
            placeholder="Summary of the independent topic"
            disabled={busy}
          />
        </div>
        <div className="admin-form-field">
          <label htmlFor="topic-tags">Tags (comma-separated)</label>
          <input
            id="topic-tags"
            type="text"
            value={tagsInput}
            onChange={(e) => setTagsInput(e.target.value)}
            placeholder="networking, distributed-systems"
            disabled={busy}
          />
        </div>
        <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'flex-end' }}>
          <button type="submit" className="btn btn-primary" disabled={busy || !categoryId}>
            <Plus size={14} /> {editingId ? 'Save Changes' : 'Create Topic'}
          </button>
          {editingId ? (
            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => {
                setEditingId(null);
                setTitle('');
                setDescription('');
                setCollectionId('');
                setTagsInput('');
              }}
            >
              Cancel
            </button>
          ) : null}
        </div>
      </form>

      <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap', alignItems: 'center', marginTop: '1rem' }}>
        <input
          type="text"
          className="input-field"
          style={{ minWidth: 220 }}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="Search active topics..."
        />
        <select
          className="input-field"
          value={filterCatId}
          onChange={(e) => setFilterCatId(e.target.value)}
        >
          <option value="">All categories</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>{c.name}</option>
          ))}
        </select>
        <label style={{ display: 'flex', gap: '0.35rem', alignItems: 'center', fontSize: '0.84rem' }}>
          <input
            type="checkbox"
            checked={includeArchived}
            onChange={(e) => setIncludeArchived(e.target.checked)}
          />
          Show archived
        </label>
        <button type="button" className="btn btn-secondary" onClick={() => void loadData()}>
          <RefreshCw size={14} /> Refresh
        </button>
      </div>

      {loading ? (
        <LoadingState label="Loading topics..." />
      ) : topics.length === 0 ? (
        <EmptyState
          title="No active topics found"
          description="Create a topic manually above or import a Content Schema V2.0 JSON package."
        />
      ) : (
        <div className="data-table-wrap" style={{ marginTop: '0.85rem' }}>
          <table className="data-table">
            <thead>
              <tr>
                <th>Title</th>
                <th>Location</th>
                <th>Status</th>
                <th>Revisions</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {topics.map((t, idx) => (
                <tr key={t.id}>
                  <td>
                    <strong>{t.title}</strong>
                    {t.tags.length > 0 ? (
                      <div className="stat-subtext">{t.tags.join(', ')}</div>
                    ) : null}
                  </td>
                  <td>
                    {t.categoryName ?? '—'}
                    {t.collectionName ? ` › ${t.collectionName}` : ''}
                  </td>
                  <td>
                    <span className={`badge ${t.isArchived ? 'badge-neutral' : statusBadge(t.availability)}`}>
                      {t.isArchived ? 'Archived' : t.availability}
                    </span>
                  </td>
                  <td>
                    {t.activePublishedRevision ? `Pub Rev ${t.activePublishedRevision}` : 'No published'}
                    {t.draftCount > 0 ? ` · ${t.draftCount} draft` : ''}
                  </td>
                  <td>
                    <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                      <button type="button" className="btn btn-ghost btn-icon" disabled={idx === 0} onClick={() => void moveTopic(idx, -1)} aria-label="Move up">
                        <ArrowUp size={14} />
                      </button>
                      <button type="button" className="btn btn-ghost btn-icon" disabled={idx === topics.length - 1} onClick={() => void moveTopic(idx, 1)} aria-label="Move down">
                        <ArrowDown size={14} />
                      </button>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        onClick={() => {
                          setEditingId(t.id);
                          setTitle(t.title);
                          setDescription(t.description ?? '');
                          setCategoryId(t.categoryId ?? categoryId);
                          setCollectionId(t.collectionId ?? '');
                          setTagsInput(t.tags.join(', '));
                        }}
                      >
                        <Edit3 size={13} /> Edit / Move
                      </button>
                      <button type="button" className="btn btn-secondary" onClick={() => void toggleArchive(t)}>
                        {t.isArchived ? <ArchiveRestore size={13} /> : <Archive size={13} />}
                        {t.isArchived ? 'Restore' : 'Archive'}
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

const UNIVERSAL_MARKDOWN_SAMPLE = `---
formatVersion: "1.0"
title: "Sample Universal Topic"
shortDescription: "Concise overview of what learners will understand and apply."
category: "Software Engineering"
tags: [architecture, guide]
estimatedMinutes: 45
prerequisites: []
relatedTopics: []
---

<!-- @section: introduction | label: Fundamental -->

# Introduction

Explain the problem and core intuition clearly.

<!-- @section: internal-working | label: Deep Dive -->

# How It Works Internally

\`\`\`mermaid
flowchart LR
  Input --> Processor --> Output
\`\`\`

<!-- @section: implementation | label: Practical -->

# Practical Implementation

\`\`\`csharp
Console.WriteLine("Hello from OVERRIDE Universal Knowledge Library");
\`\`\`

<!-- @callout: Key Takeaway | tone: tip -->
Prefer simple, readable structures before adding abstraction.

<!-- @checklist: Review Checklist -->
- Understand the core trade-offs
- Verify edge cases and failure modes
`;

export function ImportV2Panel({
  onNotify,
  onImported,
  initialUpdateTopicId,
}: {
  onNotify: NotifyFn;
  onImported: () => void;
  initialUpdateTopicId?: string | null;
}) {
  const [mode, setMode] = useState<'create' | 'update'>(initialUpdateTopicId ? 'update' : 'create');
  const [uploadMethod, setUploadMethod] = useState<'direct' | 'storage'>('direct');
  const [storageConfig, setStorageConfig] = useState<StorageUploadConfig | null>(null);
  const [uploadedIds, setUploadedIds] = useState<string[]>([]);

  const [categories, setCategories] = useState<AdminCategoryItem[]>([]);
  const [collections, setCollections] = useState<AdminCollectionItem[]>([]);
  const [topics, setTopics] = useState<AdminTopicItem[]>([]);

  const [categoryId, setCategoryId] = useState('');
  const [collectionId, setCollectionId] = useState('');
  const [targetTopicId, setTargetTopicId] = useState(initialUpdateTopicId ?? '');
  const [confirmDuplicate, setConfirmDuplicate] = useState(false);

  useEffect(() => {
    if (initialUpdateTopicId) {
      setMode('update');
      setTargetTopicId(initialUpdateTopicId);
      setConfirmDuplicate(false);
    }
  }, [initialUpdateTopicId]);

  const fileInputRef = useRef<HTMLInputElement>(null);
  const [files, setFiles] = useState<File[]>([]);
  const [busy, setBusy] = useState<'validate' | 'import' | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [validations, setValidations] = useState<V2LessonValidationItem[] | null>(null);
  const [bulkResult, setBulkResult] = useState<BulkLessonImportResponse | null>(null);
  const [singleResult, setSingleResult] = useState<LessonImportOutcomeItem | null>(null);

  useEffect(() => {
    Promise.all([
      fetchAdminCategories(false),
      fetchAdminCollections({ includeArchived: false }),
      fetchAdminTopics({ includeArchived: true, pageSize: 200 }),
    ])
      .then(([cats, cols, tops]) => {
        setCategories(cats);
        setCollections(cols);
        setTopics(tops.items);
        if (cats.length > 0) setCategoryId((prev) => prev || cats[0].id);
      })
      .catch(() => {
        // Non-fatal
      });

    fetchStorageUploadConfig()
      .then((cfg) => setStorageConfig(cfg))
      .catch(() => {
        setStorageConfig({
          enabled: false,
          bucket: 'temporary-imports',
          maxFileBytes: 5 * 1024 * 1024,
          allowedExtensions: ['.md', '.markdown', '.json'],
          signedUrlTtlSeconds: 600,
        });
      });
  }, []);

  const filteredCols = useMemo(
    () => collections.filter((c) => c.categoryId === categoryId),
    [collections, categoryId],
  );

  const hasDuplicateWarning = Boolean(
    validations?.some((v) => v.duplicateWarnings && v.duplicateWarnings.length > 0),
  );

  const cleanupActiveUploads = useCallback((ids: string[]) => {
    if (ids.length === 0) return;
    for (const id of ids) {
      void cancelKnowledgeStorageUpload(id).catch(() => {
        // Best effort; expired/abandoned uploads are also swept by backend cleanup.
      });
    }
  }, []);

  const uploadSelectedFilesToStorage = async (selectedFiles: File[]): Promise<string[]> => {
    const ids: string[] = [];
    for (const file of selectedFiles) {
      const contentType = file.name.toLowerCase().endsWith('.json')
        ? 'application/json'
        : 'text/markdown';
      const auth = await authorizeKnowledgeStorageUpload({
        fileName: file.name,
        contentType,
        fileSizeBytes: file.size,
        mode,
        targetTopicId: mode === 'update' ? targetTopicId || null : null,
      });
      await uploadFileToSignedUrl(auth.signedUploadUrl, file, auth.expectedContentType);
      ids.push(auth.uploadId);
    }
    return ids;
  };

  const handleFilesChange = (e: ChangeEvent<HTMLInputElement>) => {
    if (uploadedIds.length > 0) {
      cleanupActiveUploads(uploadedIds);
      setUploadedIds([]);
    }
    setFiles(Array.from(e.target.files ?? []));
    setValidations(null);
    setBulkResult(null);
    setSingleResult(null);
    setError(null);
    e.target.value = '';
  };

  const handleMethodChange = (nextMethod: 'direct' | 'storage') => {
    if (nextMethod === uploadMethod) return;
    if (uploadedIds.length > 0) {
      cleanupActiveUploads(uploadedIds);
      setUploadedIds([]);
    }
    setUploadMethod(nextMethod);
    setValidations(null);
    setBulkResult(null);
    setSingleResult(null);
    setError(null);
  };

  const handleValidate = async () => {
    if (files.length === 0) return;
    setBusy('validate');
    setError(null);
    setBulkResult(null);
    setSingleResult(null);
    try {
      const targetFiles = mode === 'update' ? files.slice(0, 1) : files;
      if (uploadMethod === 'storage') {
        if (mode === 'update' && !targetTopicId) {
          setError('Select an existing target topic before validating via Storage Upload.');
          return;
        }
        let activeIds = uploadedIds;
        if (activeIds.length === 0) {
          activeIds = await uploadSelectedFilesToStorage(targetFiles);
          setUploadedIds(activeIds);
        }
        const res = await validateKnowledgeStorageUploads(
          activeIds,
          mode === 'update' ? targetTopicId || undefined : undefined,
        );
        setValidations(res.results);
      } else {
        const res = await validateLessonFilesV2(
          targetFiles,
          mode === 'update' ? targetTopicId || undefined : undefined,
        );
        setValidations(res.results);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Validation failed.');
    } finally {
      setBusy(null);
    }
  };

  const handleImport = async () => {
    if (files.length === 0) return;
    setBusy('import');
    setError(null);
    try {
      if (mode === 'create') {
        if (!categoryId) {
          setError('Select a target category before importing.');
          return;
        }
        if (uploadMethod === 'storage') {
          let activeIds = uploadedIds;
          if (activeIds.length === 0) {
            activeIds = await uploadSelectedFilesToStorage(files);
            setUploadedIds(activeIds);
          }
          const res = await importNewTopicsFromStorageV2(
            activeIds,
            categoryId,
            collectionId || null,
            confirmDuplicate,
          );
          setBulkResult(res);
          // Successfully imported / no-op temp files are deleted server-side.
          if (res.conflictCount === 0 && res.failedCount === 0) {
            setUploadedIds([]);
          }
          onNotify(
            `Processed ${res.totalFiles} file(s): ${res.succeededCount} created as Draft, ${res.noOpCount} no-op, ${res.failedCount} failed.`,
          );
        } else {
          const res = await importNewTopicsV2(files, categoryId, collectionId || null, confirmDuplicate);
          setBulkResult(res);
          onNotify(
            `Processed ${res.totalFiles} file(s): ${res.succeededCount} created as Draft, ${res.noOpCount} no-op, ${res.failedCount} failed.`,
          );
        }
      } else {
        if (!targetTopicId) {
          setError('Select an existing target topic before importing a revision.');
          return;
        }
        if (uploadMethod === 'storage') {
          let activeIds = uploadedIds;
          if (activeIds.length === 0) {
            activeIds = await uploadSelectedFilesToStorage(files.slice(0, 1));
            setUploadedIds(activeIds);
          }
          const { data } = await importTopicRevisionFromStorageV2(activeIds[0], targetTopicId);
          setSingleResult(data);
          if (data.status === 'Succeeded' || data.status === 'NoOp') {
            setUploadedIds([]);
          }
          onNotify(data.message);
        } else {
          const { data } = await importTopicRevisionV2(files[0], targetTopicId);
          setSingleResult(data);
          onNotify(data.message);
        }
      }
      onImported();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Import failed.');
    } finally {
      setBusy(null);
    }
  };

  const handleCopyTemplate = async () => {
    try {
      await navigator.clipboard.writeText(UNIVERSAL_MARKDOWN_SAMPLE);
      onNotify('Universal Tagged Markdown template copied to clipboard.');
    } catch {
      onNotify('Clipboard access blocked. Use Download Sample instead.');
    }
  };

  const handleDownloadSample = () => {
    const blob = new Blob([UNIVERSAL_MARKDOWN_SAMPLE], { type: 'text/markdown;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'override-universal-topic-sample.md';
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <section className="bento-card">
      <div className="bento-card-header">
        <h2>Import Knowledge Topic (Universal Markdown or JSON)</h2>
        <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <button type="button" className="btn btn-secondary" onClick={() => void handleCopyTemplate()}>
            <Copy size={13} /> Copy Template
          </button>
          <button type="button" className="btn btn-secondary" onClick={handleDownloadSample}>
            <Download size={13} /> Download Sample
          </button>
          <span className="badge badge-lavender">Upload → Validate → Draft → Publish</span>
        </div>
      </div>

      <div className="admin-tabs" style={{ marginBottom: '1rem' }}>
        <button
          type="button"
          className={`admin-tab ${mode === 'create' ? 'active' : ''}`}
          onClick={() => {
            if (uploadedIds.length > 0) {
              cleanupActiveUploads(uploadedIds);
              setUploadedIds([]);
            }
            setMode('create');
            setConfirmDuplicate(false);
            setValidations(null);
            setBulkResult(null);
            setSingleResult(null);
            setError(null);
          }}
        >
          Create New Topic
        </button>
        <button
          type="button"
          className={`admin-tab ${mode === 'update' ? 'active' : ''}`}
          onClick={() => {
            if (uploadedIds.length > 0) {
              cleanupActiveUploads(uploadedIds);
              setUploadedIds([]);
            }
            setMode('update');
            setConfirmDuplicate(false);
            setValidations(null);
            setBulkResult(null);
            setSingleResult(null);
            setError(null);
          }}
        >
          Update Existing Topic
        </button>
      </div>

      <div style={{ display: 'flex', gap: '0.75rem', alignItems: 'center', flexWrap: 'wrap', marginBottom: '1rem' }}>
        <span style={{ fontSize: '0.84rem', fontWeight: 600 }}>Upload method:</span>
        <label style={{ display: 'flex', gap: '0.35rem', alignItems: 'center', fontSize: '0.86rem', cursor: 'pointer' }}>
          <input
            type="radio"
            name="knowledge-upload-method"
            checked={uploadMethod === 'direct'}
            onChange={() => handleMethodChange('direct')}
            disabled={busy !== null}
          />
          Direct Upload (default)
        </label>
        <label
          style={{
            display: 'flex',
            gap: '0.35rem',
            alignItems: 'center',
            fontSize: '0.86rem',
            cursor: storageConfig?.enabled === false ? 'not-allowed' : 'pointer',
            opacity: storageConfig?.enabled === false ? 0.6 : 1,
          }}
        >
          <input
            type="radio"
            name="knowledge-upload-method"
            checked={uploadMethod === 'storage'}
            onChange={() => handleMethodChange('storage')}
            disabled={busy !== null || storageConfig?.enabled === false}
          />
          Storage Upload (alternative)
        </label>
        {storageConfig?.enabled === false ? (
          <span className="stat-subtext">(Not configured on server)</span>
        ) : uploadMethod === 'storage' ? (
          <span className="badge badge-lavender">Private temp bucket · auto-deleted after import</span>
        ) : null}
      </div>

      {mode === 'create' ? (
        <div className="admin-create-form" style={{ marginBottom: '1rem' }}>
          <div className="admin-form-field">
            <label htmlFor="v2-cat">Confirm Target Category</label>
            <select
              id="v2-cat"
              value={categoryId}
              onChange={(e) => {
                setCategoryId(e.target.value);
                setCollectionId('');
              }}
            >
              <option value="">Select category</option>
              {categories.map((c) => (
                <option key={c.id} value={c.id}>{c.name}</option>
              ))}
            </select>
          </div>
          <div className="admin-form-field">
            <label htmlFor="v2-col">Confirm Collection (optional)</label>
            <select
              id="v2-col"
              value={collectionId}
              onChange={(e) => setCollectionId(e.target.value)}
              disabled={!categoryId}
            >
              <option value="">None (direct in category)</option>
              {filteredCols.map((c) => (
                <option key={c.id} value={c.id}>{c.name}</option>
              ))}
            </select>
          </div>
        </div>
      ) : (
        <div className="admin-create-form" style={{ marginBottom: '1rem' }}>
          <div className="admin-form-field">
            <label htmlFor="v2-target-topic">Select Target Topic (by ID, never title match alone)</label>
            <select
              id="v2-target-topic"
              value={targetTopicId}
              onChange={(e) => setTargetTopicId(e.target.value)}
            >
              <option value="">Choose an existing topic</option>
              {topics.map((t) => (
                <option key={t.id} value={t.id}>
                  {t.title} — {t.categoryName ?? 'No category'}
                  {t.activePublishedRevision ? ` (Pub Rev ${t.activePublishedRevision})` : ' (Draft)'}
                </option>
              ))}
            </select>
          </div>
        </div>
      )}

      <div className="upload-zone">
        <FileJson size={26} style={{ color: 'var(--color-lavender)' }} />
        <h3>
          {files.length > 0
            ? `${files.length} file(s) selected`
            : mode === 'create'
              ? 'Select Universal Tagged Markdown (.md) or JSON (.json) files (up to 20, 5 MB each)'
              : 'Select a single .md or .json file for the replacement draft revision'}
        </h3>
        <p>
          Supports <strong>Universal Tagged Markdown</strong> (<code>formatVersion: "1.0"</code>, no mandatory difficulty levels)
          as well as legacy <code>schemaVersion: "2.0"</code> and <code>"2.1"</code> JSON packages.
          Permanent topic IDs and revision numbers are assigned automatically by the backend.
        </p>
        <input
          ref={fileInputRef}
          type="file"
          accept=".md,.markdown,.json,text/markdown,application/json"
          multiple={mode === 'create'}
          onChange={handleFilesChange}
          className="sr-only"
        />
        <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', justifyContent: 'center' }}>
          <button type="button" className="btn btn-secondary" onClick={() => fileInputRef.current?.click()}>
            Choose File{mode === 'create' ? '(s)' : ''}
          </button>
          <button
            type="button"
            className="btn btn-secondary"
            disabled={files.length === 0 || busy !== null}
            onClick={() => void handleValidate()}
          >
            {busy === 'validate' ? 'Validating...' : 'Validate'}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            disabled={files.length === 0 || busy !== null}
            onClick={() => void handleImport()}
          >
            {busy === 'import' ? 'Importing...' : 'Import as Draft'}
          </button>
          {uploadedIds.length > 0 ? (
            <button
              type="button"
              className="btn btn-secondary"
              disabled={busy !== null}
              onClick={() => {
                cleanupActiveUploads(uploadedIds);
                setUploadedIds([]);
                setFiles([]);
                setValidations(null);
                setError(null);
                onNotify('Temporary upload cancelled and queued for cleanup.');
              }}
            >
              Cancel Upload
            </button>
          ) : null}
        </div>
      </div>

      {mode === 'create' && hasDuplicateWarning ? (
        <label style={{ display: 'flex', gap: '0.45rem', alignItems: 'center', marginTop: '0.85rem', fontSize: '0.88rem' }}>
          <AlertTriangle size={16} style={{ color: 'var(--color-amber)' }} />
          <input
            type="checkbox"
            checked={confirmDuplicate}
            onChange={(e) => setConfirmDuplicate(e.target.checked)}
          />
          I confirm I intentionally want to create a separate independent topic even if a similar title exists.
        </label>
      ) : null}

      {error ? (
        <div className="admin-inline-error" role="alert" style={{ marginTop: '1rem' }}>
          {error}
        </div>
      ) : null}

      {validations ? (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', marginTop: '1rem' }}>
          {validations.map((v) => (
            <div key={v.fileName} className="validation-panel">
              <div className="bento-card-header" style={{ marginBottom: 0 }}>
                <span className={`badge ${v.valid ? 'badge-success' : 'badge-danger'}`}>
                  {v.valid
                    ? v.summary?.schemaVersion === '3.0'
                      ? 'Valid Universal Markdown'
                      : `Valid V${v.summary?.schemaVersion || '2.0'}`
                    : 'Invalid'}
                </span>
                <strong>{v.fileName}</strong>
              </div>
              {v.summary ? (
                <div className="topic-meta-row">
                  <span><strong>{v.summary.title}</strong></span>
                  {v.summary.topicScope ? (
                    <span className="badge badge-lavender">{v.summary.topicScope}</span>
                  ) : null}
                  {v.summary.schemaVersion !== '3.0' ? (
                    <span>{v.summary.levelCount} levels</span>
                  ) : null}
                  {(v.summary.chapterCount ?? 0) > 0 ? (
                    <span>{v.summary.chapterCount} chapters</span>
                  ) : null}
                  {(v.summary.subtopicCount ?? 0) > 0 ? (
                    <span>{v.summary.subtopicCount} concepts/subtopics</span>
                  ) : null}
                  <span>{v.summary.sectionCount} sections</span>
                  <span>{v.summary.blockCount} blocks</span>
                  <span>{v.summary.questionCount} questions</span>
                  {v.summary.totalEstimatedMinutes > 0 ? (
                    <span>{v.summary.totalEstimatedMinutes} min total</span>
                  ) : null}
                  {v.summary.suggestedCategory ? <span>Suggested: {v.summary.suggestedCategory}{v.summary.suggestedCollection ? ` › ${v.summary.suggestedCollection}` : ''}</span> : null}
                  {mode === 'update' && v.summary.currentRevision ? (
                    <span>Revision {v.summary.currentRevision} → Draft Rev {v.summary.nextRevision}</span>
                  ) : null}
                </div>
              ) : null}
              {v.errors.length > 0 ? (
                <ul className="validation-list errors">
                  {v.errors.map((e, i) => <li key={i}>{e}</li>)}
                </ul>
              ) : null}
              {v.warnings.length > 0 ? (
                <ul className="validation-list warnings">
                  {v.warnings.map((w, i) => <li key={i}>{w}</li>)}
                </ul>
              ) : null}
            </div>
          ))}
        </div>
      ) : null}

      {bulkResult ? (
        <div className="validation-panel" style={{ marginTop: '1rem' }}>
          <strong>
            Batch Complete: {bulkResult.succeededCount} succeeded · {bulkResult.noOpCount} no-op · {bulkResult.failedCount} failed
          </strong>
          <ul className="validation-list" style={{ marginTop: '0.4rem' }}>
            {bulkResult.results.map((r) => (
              <li key={`${r.fileName}-${r.topicId ?? 'err'}`}>
                <span className={`badge ${statusBadge(r.status)}`} style={{ marginRight: '0.4rem' }}>{r.status}</span>
                <strong>{r.fileName}</strong>: {r.message}
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {singleResult ? (
        <div className="validation-panel" style={{ marginTop: '1rem' }}>
          <span className={`badge ${statusBadge(singleResult.status)}`} style={{ marginRight: '0.4rem' }}>
            {singleResult.status}
          </span>
          <strong>{singleResult.message}</strong>
        </div>
      ) : null}
    </section>
  );
}
