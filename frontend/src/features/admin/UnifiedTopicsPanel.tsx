import { useCallback, useEffect, useState } from 'react';
import {
  Archive,
  ArchiveRestore,
  Eye,
  History,
  RefreshCw,
  Send,
  Trash2,
  Upload,
} from 'lucide-react';
import {
  archiveAdminTopic,
  deleteTopicContent,
  fetchAdminCategories,
  fetchAdminLessonDetail,
  fetchAdminLessons,
  fetchAdminTopics,
  fetchTopicDeleteContentImpact,
  publishAdminLesson,
  restoreAdminTopic,
  unpublishAdminLesson,
} from '../../lib/api';
import type {
  AdminCategoryItem,
  AdminLessonSummary,
  AdminTopicItem,
  DeleteContentImpact,
  DifficultyLevel,
  LessonDocument,
} from '../../types';
import { EmptyState, LoadingState, Modal } from '../../components/SharedUI';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import { AssessmentPanel } from '../../components/workspace/AssessmentPanel';
import { countHierarchyStats, flattenLevelSections } from '../../lib/lessonHierarchy';

interface UnifiedTopicsPanelProps {
  onNotify: (msg: string) => void;
  onUpdateTopicContent: (topicId: string) => void;
  onStatsChanged: () => void;
}

function statusBadge(status: string): string {
  switch (status) {
    case 'Published':
    case 'Available':
      return 'badge-success';
    case 'Draft':
      return 'badge-peach';
    case 'Deleted':
      return 'badge-danger';
    case 'Archived':
    default:
      return 'badge-neutral';
  }
}

export function UnifiedTopicsPanel({
  onNotify,
  onUpdateTopicContent,
  onStatsChanged,
}: UnifiedTopicsPanelProps) {
  const [topics, setTopics] = useState<AdminTopicItem[]>([]);
  const [categories, setCategories] = useState<AdminCategoryItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState<string | null>(null);

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('');

  // Revision History dialog
  const [historyTopic, setHistoryTopic] = useState<AdminTopicItem | null>(null);
  const [historyRevisions, setHistoryRevisions] = useState<AdminLessonSummary[]>([]);
  const [historyLoading, setHistoryLoading] = useState(false);

  // Preview dialog
  const [previewDoc, setPreviewDoc] = useState<LessonDocument | null>(null);
  const [previewMeta, setPreviewMeta] = useState<{ title: string; status: string; revision: number } | null>(null);
  const [previewLevel, setPreviewLevel] = useState<DifficultyLevel>('beginner');
  const [previewOpen, setPreviewOpen] = useState(false);
  const [previewLoading, setPreviewLoading] = useState(false);

  // Delete Content dialog
  const [deleteTarget, setDeleteTarget] = useState<AdminTopicItem | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeleteContentImpact | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [confirmTitle, setConfirmTitle] = useState('');
  const [deleteReason, setDeleteReason] = useState('');
  const [deleting, setDeleting] = useState(false);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [cats, topicRes] = await Promise.all([
        fetchAdminCategories(true),
        fetchAdminTopics({
          search: search.trim() || undefined,
          categoryId: categoryFilter || undefined,
          status: statusFilter || undefined,
          includeArchived: statusFilter === '' || statusFilter === 'Archived',
          includeDeleted: statusFilter === 'Deleted',
          pageSize: 100,
        }),
      ]);
      setCategories(cats);
      setTopics(topicRes.items);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load topics.');
    } finally {
      setLoading(false);
    }
  }, [search, statusFilter, categoryFilter, onNotify]);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  const openLessonPreview = async (lessonId: string, title: string, status: string, revision: number) => {
    setPreviewOpen(true);
    setPreviewLoading(true);
    setPreviewDoc(null);
    setPreviewMeta({ title, status, revision });
    try {
      const detail = await fetchAdminLessonDetail(lessonId);
      setPreviewDoc(detail.document);
      setPreviewLevel(detail.document.levels?.[0]?.level ?? 'beginner');
    } catch (err) {
      setPreviewOpen(false);
      onNotify(err instanceof Error ? err.message : 'Unable to load topic preview.');
    } finally {
      setPreviewLoading(false);
    }
  };

  const openRevisionHistory = async (topic: AdminTopicItem) => {
    setHistoryTopic(topic);
    setHistoryRevisions([]);
    setHistoryLoading(true);
    try {
      const res = await fetchAdminLessons({ topicId: topic.id, page: 1, pageSize: 100 });
      setHistoryRevisions(res.items.sort((a, b) => b.revision - a.revision));
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load revision history.');
    } finally {
      setHistoryLoading(false);
    }
  };

  const handlePublish = async (lessonId: string, label: string) => {
    setBusyId(lessonId);
    try {
      await publishAdminLesson(lessonId);
      onNotify(`Published ${label}.`);
      await loadData();
      onStatsChanged();
      if (historyTopic) await openRevisionHistory(historyTopic);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Publish failed.');
    } finally {
      setBusyId(null);
    }
  };

  const handleUnpublish = async (lessonId: string, label: string) => {
    setBusyId(lessonId);
    try {
      await unpublishAdminLesson(lessonId, 'Unpublished from Unified Topic Management');
      onNotify(`Unpublished ${label}.`);
      await loadData();
      onStatsChanged();
      if (historyTopic) await openRevisionHistory(historyTopic);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unpublish failed.');
    } finally {
      setBusyId(null);
    }
  };

  const handleToggleArchive = async (topic: AdminTopicItem) => {
    setBusyId(topic.id);
    try {
      if (topic.isArchived) {
        await restoreAdminTopic(topic.id, 'Restored from Unified Topic Management');
        onNotify(`Restored "${topic.title}".`);
      } else {
        await archiveAdminTopic(topic.id, true);
        onNotify(`Archived "${topic.title}".`);
      }
      await loadData();
      onStatsChanged();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to update archive status.');
    } finally {
      setBusyId(null);
    }
  };

  const openDeleteContentDialog = async (topic: AdminTopicItem) => {
    setDeleteTarget(topic);
    setDeleteImpact(null);
    setConfirmTitle('');
    setDeleteReason('');
    setDeleteImpactLoading(true);
    try {
      const impact = await fetchTopicDeleteContentImpact(topic.id);
      setDeleteImpact(impact);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load deletion impact preview.');
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const handleConfirmDeleteContent = async () => {
    if (!deleteTarget) return;
    setDeleting(true);
    try {
      const result = await deleteTopicContent(deleteTarget.id, confirmTitle.trim(), deleteReason.trim());
      onNotify(
        `Deleted ${result.deletedRevisions} revision(s) for "${result.title}". Preserved ${result.preservedAssessmentAttempts} assessment attempt(s) and all learner history.`,
      );
      setDeleteTarget(null);
      setDeleteImpact(null);
      await loadData();
      onStatsChanged();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to delete topic content.');
    } finally {
      setDeleting(false);
    }
  };

  const isUniversalPreview = Boolean(
    previewDoc && (previewDoc.schemaVersion === '3.0' || !previewDoc.levels || previewDoc.levels.length === 0),
  );
  const activePreviewLevelData = !isUniversalPreview
    ? (previewDoc?.levels?.find((l) => l.level === previewLevel) ?? previewDoc?.levels?.[0] ?? null)
    : null;

  return (
    <section className="bento-card">
      <div className="bento-card-header">
        <div>
          <h2>Manage Topics</h2>
          <p className="stat-subtext" style={{ marginTop: '0.15rem' }}>
            Each independent topic appears once. Revisions are grouped inside Revision History.
          </p>
        </div>
        <button type="button" className="btn btn-secondary" onClick={() => void loadData()} disabled={loading}>
          <RefreshCw size={14} /> Refresh
        </button>
      </div>

      <div className="filter-toolbar" style={{ marginBottom: '0.9rem' }}>
        <input
          type="search"
          className="form-input"
          style={{ minWidth: 220, flex: '1 1 220px' }}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder="Search topics by title..."
          aria-label="Search topics"
        />
        <select
          className="form-input"
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value)}
          aria-label="Filter by status"
        >
          <option value="">All Active &amp; Archived</option>
          <option value="Published">Published</option>
          <option value="Draft">Draft Only</option>
          <option value="Archived">Archived</option>
          <option value="Deleted">Deleted Content</option>
        </select>
        <select
          className="form-input"
          value={categoryFilter}
          onChange={(e) => setCategoryFilter(e.target.value)}
          aria-label="Filter by category"
        >
          <option value="">All Categories</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>{c.name}</option>
          ))}
        </select>
      </div>

      {loading ? (
        <LoadingState label="Loading topics..." />
      ) : topics.length === 0 ? (
        <EmptyState
          title="No topics match the current filter"
          description="Use Import Content to upload a V2.0 topic JSON file, or adjust your search and filters."
        />
      ) : (
        <div className="data-table-wrap">
          <table className="data-table">
            <thead>
              <tr>
                <th>Topic</th>
                <th>Category / Collection</th>
                <th>Status</th>
                <th>Revisions</th>
                <th>Updated</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {topics.map((t) => {
                const status = t.contentStatus ?? (t.isContentDeleted ? 'Deleted' : t.isArchived ? 'Archived' : t.activePublishedRevision ? 'Published' : 'Draft');
                const previewLessonId = t.latestDraftLessonId ?? t.activePublishedLessonId ?? null;
                const previewRev = t.latestDraftLessonId ? (t.latestDraftRevision ?? 1) : (t.activePublishedRevision ?? 1);
                const isBusy = busyId === t.id || (t.activePublishedLessonId && busyId === t.activePublishedLessonId) || (t.latestDraftLessonId && busyId === t.latestDraftLessonId);

                return (
                  <tr key={t.id}>
                    <td>
                      <strong>{t.title}</strong>
                      <div className="stat-subtext" style={{ fontFamily: 'monospace', fontSize: '0.75rem' }}>{t.id}</div>
                    </td>
                    <td>
                      {t.categoryName ?? '—'}
                      {t.collectionName ? <div className="stat-subtext">{t.collectionName}</div> : null}
                    </td>
                    <td>
                      <span className={`badge ${statusBadge(status)}`}>{status}</span>
                    </td>
                    <td>
                      <div style={{ fontSize: '0.85rem' }}>
                        {t.activePublishedRevision ? <span>Published: <strong>Rev {t.activePublishedRevision}</strong></span> : <span className="stat-subtext">No published</span>}
                      </div>
                      {t.latestDraftRevision ? (
                        <div className="stat-subtext">Latest Draft: Rev {t.latestDraftRevision}</div>
                      ) : null}
                    </td>
                    <td style={{ whiteSpace: 'nowrap', fontSize: '0.84rem' }}>
                      {new Date(t.updatedAtUtc).toLocaleDateString()}
                    </td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                        {previewLessonId && !t.isContentDeleted ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={Boolean(isBusy)}
                            onClick={() => void openLessonPreview(previewLessonId, t.title, status, previewRev)}
                            title="Preview latest revision"
                          >
                            <Eye size={13} /> Preview
                          </button>
                        ) : null}
                        <button
                          type="button"
                          className="btn btn-secondary"
                          disabled={Boolean(isBusy)}
                          onClick={() => onUpdateTopicContent(t.id)}
                          title="Upload a new V2.0 JSON revision for this topic"
                        >
                          <Upload size={13} /> Update
                        </button>
                        {!t.isContentDeleted && t.latestDraftLessonId && !t.activePublishedRevision ? (
                          <button
                            type="button"
                            className="btn btn-primary"
                            disabled={Boolean(isBusy)}
                            onClick={() => void handlePublish(t.latestDraftLessonId!, `${t.title} (Rev ${t.latestDraftRevision ?? 1})`)}
                          >
                            <Send size={13} /> Publish
                          </button>
                        ) : null}
                        {!t.isContentDeleted && t.activePublishedLessonId ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={Boolean(isBusy)}
                            onClick={() => void handleUnpublish(t.activePublishedLessonId!, `${t.title} (Rev ${t.activePublishedRevision})`)}
                          >
                            Unpublish
                          </button>
                        ) : null}
                        {!t.isContentDeleted && t.totalRevisions > 0 ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={Boolean(isBusy)}
                            onClick={() => void openRevisionHistory(t)}
                          >
                            <History size={13} /> History ({t.totalRevisions})
                          </button>
                        ) : null}
                        {!t.isContentDeleted ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={Boolean(isBusy)}
                            onClick={() => void handleToggleArchive(t)}
                          >
                            {t.isArchived ? <ArchiveRestore size={13} /> : <Archive size={13} />}
                            {t.isArchived ? 'Restore' : 'Archive'}
                          </button>
                        ) : null}
                        {!t.isContentDeleted ? (
                          <button
                            type="button"
                            className="btn btn-secondary"
                            style={{ color: 'var(--color-danger)' }}
                            disabled={Boolean(isBusy)}
                            onClick={() => void openDeleteContentDialog(t)}
                          >
                            <Trash2 size={13} /> Delete
                          </button>
                        ) : null}
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      {/* Revision History Modal (Metadata-Only for Superseded Revisions) */}
      <Modal
        open={Boolean(historyTopic)}
        title={historyTopic ? `Revision History — ${historyTopic.title}` : 'Revision History'}
        onClose={() => setHistoryTopic(null)}
      >
        {historyLoading ? (
          <LoadingState label="Loading revisions..." />
        ) : historyRevisions.length === 0 ? (
          <EmptyState title="No revisions found" description="Upload a V2.0 JSON file to create a revision." />
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
            <div className="stat-subtext" style={{ display: 'flex', gap: '1rem', flexWrap: 'wrap' }}>
              <span><strong>Total revisions:</strong> {historyRevisions.length}</span>
              <span><strong>Updates:</strong> {Math.max(0, historyRevisions.length - 1)}</span>
            </div>
            <p className="stat-subtext" style={{ margin: 0 }}>
              Superseded revisions retain lightweight metadata only. Full educational payloads are kept only for the active published revision and any unpublished replacement draft.
            </p>
            <div className="data-table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Revision</th>
                    <th>Status</th>
                    <th>Updated</th>
                    <th>Updated By</th>
                    <th>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {historyRevisions.map((rev) => {
                    const isSuperseded = Boolean(rev.payloadPurged) || (!rev.isActivePublished && rev.status === 'Published');
                    const statusLabel = rev.isActivePublished
                      ? 'Active Published'
                      : isSuperseded
                        ? 'Superseded (Metadata Only)'
                        : rev.status;
                    return (
                      <tr key={rev.id}>
                        <td><strong>Rev {rev.revision}</strong></td>
                        <td>
                          <span className={`badge ${rev.isActivePublished ? 'badge-success' : rev.status === 'Draft' ? 'badge-peach' : 'badge-neutral'}`}>
                            {statusLabel}
                          </span>
                        </td>
                        <td style={{ whiteSpace: 'nowrap' }}>{new Date(rev.updatedAtUtc).toLocaleString()}</td>
                        <td>{rev.publishedByDisplayName ?? '—'}</td>
                        <td>
                          <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                            {!isSuperseded ? (
                              <button
                                type="button"
                                className="btn btn-secondary"
                                onClick={() => void openLessonPreview(rev.id, rev.title, statusLabel, rev.revision)}
                              >
                                <Eye size={13} /> Preview
                              </button>
                            ) : null}
                            {!rev.isActivePublished && rev.status === 'Draft' && !isSuperseded ? (
                              <button
                                type="button"
                                className="btn btn-primary"
                                disabled={busyId === rev.id}
                                onClick={() => void handlePublish(rev.id, `Rev ${rev.revision}`)}
                              >
                                <Send size={13} /> Publish
                              </button>
                            ) : null}
                            {rev.isActivePublished ? (
                              <button
                                type="button"
                                className="btn btn-secondary"
                                disabled={busyId === rev.id}
                                onClick={() => void handleUnpublish(rev.id, `Rev ${rev.revision}`)}
                              >
                                Unpublish
                              </button>
                            ) : null}
                            {isSuperseded ? (
                              <span className="stat-subtext">Metadata only</span>
                            ) : null}
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </Modal>

      {/* Preview Modal */}
      <Modal
        open={previewOpen}
        title={previewMeta ? `Preview: ${previewMeta.title} (Rev ${previewMeta.revision} · ${previewMeta.status})` : 'Preview'}
        onClose={() => setPreviewOpen(false)}
      >
        {previewLoading ? (
          <LoadingState label="Loading lesson preview..." />
        ) : previewDoc && (isUniversalPreview || activePreviewLevelData) ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            {!isUniversalPreview && previewDoc.levels && previewDoc.levels.length > 0 ? (
              <div className="difficulty-selector" role="tablist" aria-label="Preview difficulty level">
                {previewDoc.levels.map((lvl) => (
                  <button
                    key={lvl.level}
                    type="button"
                    role="tab"
                    aria-selected={previewLevel === lvl.level}
                    className={`difficulty-tab ${previewLevel === lvl.level ? 'active' : ''}`}
                    onClick={() => setPreviewLevel(lvl.level)}
                  >
                    {lvl.level.charAt(0).toUpperCase() + lvl.level.slice(1)}
                  </button>
                ))}
              </div>
            ) : (
              <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center', flexWrap: 'wrap' }}>
                <span className="badge badge-lavender">Universal V3.0</span>
                {previewDoc.topicScope ? (
                  <span className="badge badge-neutral">{previewDoc.topicScope}</span>
                ) : null}
                {previewDoc.estimatedMinutes && previewDoc.estimatedMinutes > 0 ? (
                  <span className="stat-subtext">{previewDoc.estimatedMinutes} min estimated</span>
                ) : null}
              </div>
            )}
            {(() => {
              const target = isUniversalPreview ? previewDoc : activePreviewLevelData!;
              const stats = countHierarchyStats(target);
              const flat = flattenLevelSections(target);
              return (
                <>
                  {stats.chapters > 0 || previewDoc.topicScope ? (
                    <div className="topic-meta-row" style={{ marginBottom: '0.25rem' }}>
                      {!isUniversalPreview && previewDoc.topicScope ? (
                        <span className="badge badge-lavender">{previewDoc.topicScope}</span>
                      ) : null}
                      {stats.chapters > 0 ? <span>{stats.chapters} chapters</span> : null}
                      {stats.subtopics > 0 ? <span>{stats.subtopics} subtopics</span> : null}
                      <span>{stats.sections} learning sections</span>
                    </div>
                  ) : null}
                  {flat.map(({ section: sec, hierarchyPath }) => (
                    <div key={sec.id} className="card-surface" style={{ padding: '1rem', borderRadius: 'var(--radius-md)' }}>
                      {hierarchyPath ? (
                        <div className="hierarchy-reading-path">{hierarchyPath}</div>
                      ) : null}
                      <h3 style={{ marginTop: 0 }}>{sec.title}</h3>
                      {sec.blocks.map((blk) => (
                        <ContentBlockRenderer key={blk.id} block={blk} />
                      ))}
                    </div>
                  ))}
                </>
              );
            })()}
            {activePreviewLevelData?.assessment ? (
              <AssessmentPanel
                assessment={activePreviewLevelData.assessment}
                difficultyLevel={activePreviewLevelData.level}
                levelLabel={activePreviewLevelData.level.charAt(0).toUpperCase() + activePreviewLevelData.level.slice(1)}
              />
            ) : null}
          </div>
        ) : null}
      </Modal>

      {/* Safe Delete Content Modal */}
      <Modal
        open={Boolean(deleteTarget)}
        title={deleteTarget ? `Delete Content — ${deleteTarget.title}` : 'Delete Content'}
        onClose={() => !deleting && setDeleteTarget(null)}
      >
        {deleteImpactLoading ? (
          <LoadingState label="Calculating deletion impact..." />
        ) : deleteImpact && deleteTarget ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            <div className="validation-panel">
              <strong style={{ color: 'var(--color-danger)' }}>What will be removed:</strong>
              <ul className="validation-list errors" style={{ marginTop: '0.4rem' }}>
                {deleteImpact.willRemove.map((item, idx) => <li key={idx}>{item}</li>)}
              </ul>
            </div>

            <div className="validation-panel">
              <strong style={{ color: 'var(--color-success)' }}>What will be preserved ({deleteImpact.affectedLearners} affected learner(s)):</strong>
              <ul className="validation-list" style={{ marginTop: '0.4rem' }}>
                {deleteImpact.willPreserve.map((item, idx) => <li key={idx}>{item}</li>)}
              </ul>
            </div>

            <div className="admin-form-field">
              <label htmlFor="delete-reason">Administrative reason (required)</label>
              <textarea
                id="delete-reason"
                className="input-field"
                rows={2}
                value={deleteReason}
                onChange={(e) => setDeleteReason(e.target.value)}
                placeholder="Explain why this topic content is being deleted..."
                disabled={deleting}
              />
            </div>

            <div className="admin-form-field">
              <label htmlFor="delete-confirm-title">
                Type <strong>{deleteTarget.title}</strong> to confirm:
              </label>
              <input
                id="delete-confirm-title"
                type="text"
                className="input-field"
                value={confirmTitle}
                onChange={(e) => setConfirmTitle(e.target.value)}
                placeholder={deleteTarget.title}
                disabled={deleting}
              />
            </div>

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
              <button type="button" className="btn btn-secondary" disabled={deleting} onClick={() => setDeleteTarget(null)}>
                Cancel
              </button>
              <button
                type="button"
                className="btn btn-primary"
                style={{ backgroundColor: 'var(--color-danger)', borderColor: 'var(--color-danger)' }}
                disabled={
                  deleting
                  || !deleteReason.trim()
                  || confirmTitle.trim().toLowerCase() !== deleteTarget.title.trim().toLowerCase()
                }
                onClick={() => void handleConfirmDeleteContent()}
              >
                <Trash2 size={14} /> {deleting ? 'Deleting...' : 'Delete Content & Preserve History'}
              </button>
            </div>
          </div>
        ) : null}
      </Modal>
    </section>
  );
}
