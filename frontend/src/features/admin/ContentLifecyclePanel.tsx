import { useCallback, useEffect, useState } from 'react';
import { AlertTriangle, Archive, ArchiveRestore, EyeOff, RefreshCw, ShieldAlert, Trash2 } from 'lucide-react';
import {
  archiveAdminTopic,
  deleteAdminLesson,
  deleteAdminTopicPermanent,
  fetchAdminAuditLogs,
  fetchAdminLessons,
  fetchAdminTopics,
  fetchLessonDependencies,
  fetchTopicDependencies,
  rebuildSearchIndex,
  restoreAdminTopic,
  unpublishAdminLesson,
} from '../../lib/api';
import type {
  AdminAuditLogItem,
  AdminLessonSummary,
  AdminTopicItem,
  ContentDependencySummary,
} from '../../types';
import { EmptyState, LoadingState, Modal } from '../../components/SharedUI';

type ConfirmAction =
  | { kind: 'delete-topic'; topic: AdminTopicItem }
  | { kind: 'delete-lesson'; lesson: AdminLessonSummary }
  | { kind: 'unpublish-lesson'; lesson: AdminLessonSummary };

export function ContentLifecyclePanel({ onNotify }: { onNotify: (msg: string) => void }) {
  const [topics, setTopics] = useState<AdminTopicItem[]>([]);
  const [lessons, setLessons] = useState<AdminLessonSummary[]>([]);
  const [auditLogs, setAuditLogs] = useState<AdminAuditLogItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [reindexing, setReindexing] = useState(false);

  const [confirmTarget, setConfirmTarget] = useState<ConfirmAction | null>(null);
  const [deps, setDeps] = useState<ContentDependencySummary | null>(null);
  const [depsLoading, setDepsLoading] = useState(false);
  const [typedConfirm, setTypedConfirm] = useState('');
  const [reason, setReason] = useState('');
  const [executing, setExecuting] = useState(false);

  const loadAll = useCallback(async () => {
    setLoading(true);
    try {
      const [tRes, lRes, aRes] = await Promise.all([
        fetchAdminTopics({ includeArchived: true, pageSize: 100 }),
        fetchAdminLessons({ pageSize: 100 }),
        fetchAdminAuditLogs({ pageSize: 25 }),
      ]);
      setTopics(tRes.items);
      setLessons(lRes.items);
      setAuditLogs(aRes.items);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to load lifecycle data.');
    } finally {
      setLoading(false);
    }
  }, [onNotify]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  const openConfirm = async (action: ConfirmAction) => {
    setConfirmTarget(action);
    setTypedConfirm('');
    setReason('');
    setDeps(null);
    setDepsLoading(true);
    try {
      const summary =
        action.kind === 'delete-topic'
          ? await fetchTopicDependencies(action.topic.id)
          : await fetchLessonDependencies(action.lesson.id);
      setDeps(summary);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to inspect dependencies.');
    } finally {
      setDepsLoading(false);
    }
  };

  const handleConfirmExecute = async () => {
    if (!confirmTarget || executing) return;
    setExecuting(true);
    try {
      if (confirmTarget.kind === 'unpublish-lesson') {
        await unpublishAdminLesson(confirmTarget.lesson.id, reason);
        onNotify(`Unpublished "${confirmTarget.lesson.title}" Rev ${confirmTarget.lesson.revision}. Removed from search and learner access.`);
      } else if (confirmTarget.kind === 'delete-lesson') {
        await deleteAdminLesson(confirmTarget.lesson.id, reason);
        onNotify(`Deleted revision ${confirmTarget.lesson.revision} of "${confirmTarget.lesson.title}".`);
      } else if (confirmTarget.kind === 'delete-topic') {
        await deleteAdminTopicPermanent(confirmTarget.topic.id, typedConfirm, reason);
        onNotify(`Permanently deleted topic "${confirmTarget.topic.title}".`);
      }
      setConfirmTarget(null);
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Operation could not be completed.');
    } finally {
      setExecuting(false);
    }
  };

  const handleArchiveToggle = async (topic: AdminTopicItem) => {
    try {
      if (topic.isArchived) {
        await restoreAdminTopic(topic.id);
        onNotify(`Restored "${topic.title}".`);
      } else {
        await archiveAdminTopic(topic.id, true);
        onNotify(`Archived "${topic.title}". Excluded from Library and search.`);
      }
      await loadAll();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Unable to update topic archive status.');
    }
  };

  const handleReindex = async () => {
    setReindexing(true);
    try {
      const res = await rebuildSearchIndex();
      onNotify(`Search index rebuilt: ${res.indexedEntries} searchable entries indexed.`);
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to rebuild search index.');
    } finally {
      setReindexing(false);
    }
  };

  if (loading) {
    return <LoadingState label="Loading content lifecycle & audit logs..." />;
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="bento-card" style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'center', gap: '0.75rem' }}>
        <div>
          <h3 style={{ margin: 0, fontSize: '1.02rem' }}>Content Lifecycle, Deletion & Search Sync</h3>
          <p className="page-subtitle" style={{ marginTop: '0.2rem' }}>
            Unpublish, archive, restore, or safely delete drafts and unused revisions. Protected learner history is never silently cascaded.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.5rem' }}>
          <button type="button" className="btn btn-secondary btn-sm" disabled={reindexing} onClick={() => void handleReindex()}>
            <RefreshCw size={14} className={reindexing ? 'spin' : ''} /> {reindexing ? 'Reindexing...' : 'Rebuild Search Index'}
          </button>
          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void loadAll()}>
            <RefreshCw size={14} /> Refresh
          </button>
        </div>
      </div>

      <div className="bento-card">
        <h3 style={{ marginTop: 0, fontSize: '0.96rem' }}>Independent Topics</h3>
        {topics.length === 0 ? (
          <EmptyState title="No topics found" description="Create or import topics to manage their lifecycle here." />
        ) : (
          <div className="table-wrap">
            <table className="admin-table">
              <thead>
                <tr><th>Topic</th><th>Status</th><th className="col-num">Revisions</th><th className="col-actions">Actions</th></tr>
              </thead>
              <tbody>
                {topics.map((t) => (
                  <tr key={t.id}>
                    <td>
                      <strong>{t.title}</strong>
                      <div className="stat-subtext">{t.categoryName ?? ''}{t.collectionName ? ` · ${t.collectionName}` : ''}</div>
                    </td>
                    <td>
                      <span className={`badge ${t.isArchived ? 'badge-danger' : t.activePublishedRevision ? 'badge-success' : 'badge-peach'}`}>
                        {t.isArchived ? 'Archived' : t.activePublishedRevision ? `Published (Rev ${t.activePublishedRevision})` : 'Draft Only'}
                      </span>
                    </td>
                    <td className="col-num">{t.totalRevisions} ({t.draftCount} draft)</td>
                    <td className="col-actions">
                      <div className="table-actions-group">
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => void handleArchiveToggle(t)}>
                          {t.isArchived ? <><ArchiveRestore size={13} /> Restore</> : <><Archive size={13} /> Archive</>}
                        </button>
                        <button type="button" className="btn btn-danger btn-sm" onClick={() => void openConfirm({ kind: 'delete-topic', topic: t })}>
                          <Trash2 size={13} /> Delete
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

      <div className="bento-card">
        <h3 style={{ marginTop: 0, fontSize: '0.96rem' }}>Lesson Revisions</h3>
        {lessons.length === 0 ? (
          <EmptyState title="No lesson revisions" description="Uploaded drafts and published revisions will appear here." />
        ) : (
          <div className="table-wrap">
            <table className="admin-table">
              <thead>
                <tr><th>Title</th><th className="col-num">Rev</th><th>Status</th><th className="col-actions">Actions</th></tr>
              </thead>
              <tbody>
                {lessons.map((l) => (
                  <tr key={l.id}>
                    <td><strong>{l.title}</strong> <span className="stat-subtext">({l.topicId})</span></td>
                    <td className="col-num">v{l.revision}</td>
                    <td>
                      <span className={`badge ${l.isActivePublished ? 'badge-success' : l.status === 'Draft' ? 'badge-peach' : 'badge-neutral'}`}>
                        {l.isActivePublished ? 'Published (Active)' : l.status}
                      </span>
                    </td>
                    <td className="col-actions">
                      <div className="table-actions-group">
                        {l.isActivePublished ? (
                          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openConfirm({ kind: 'unpublish-lesson', lesson: l })}>
                            <EyeOff size={13} /> Unpublish
                          </button>
                        ) : (
                          <button type="button" className="btn btn-danger btn-sm" onClick={() => void openConfirm({ kind: 'delete-lesson', lesson: l })}>
                            <Trash2 size={13} /> Delete Revision
                          </button>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="bento-card">
        <h3 style={{ marginTop: 0, fontSize: '0.96rem' }}>Administrative Audit Log</h3>
        {auditLogs.length === 0 ? (
          <p className="page-subtitle">No destructive or lifecycle administrative actions recorded yet.</p>
        ) : (
          <div className="table-wrap">
            <table className="admin-table">
              <thead>
                <tr><th>Time</th><th>Admin</th><th>Action</th><th>Target</th><th>Result</th><th>Reason</th></tr>
              </thead>
              <tbody>
                {auditLogs.map((a) => (
                  <tr key={a.id}>
                    <td style={{ whiteSpace: 'nowrap' }}>{new Date(a.createdAtUtc).toLocaleString()}</td>
                    <td>{a.adminDisplayName}</td>
                    <td><code>{a.action}</code></td>
                    <td>{a.targetTitle ?? a.targetId}{a.revision ? ` (Rev ${a.revision})` : ''}</td>
                    <td><span className={`badge ${a.result === 'Succeeded' ? 'badge-success' : a.result === 'Blocked' ? 'badge-peach' : 'badge-danger'}`}>{a.result}</span></td>
                    <td>{a.reason ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Modal
        open={Boolean(confirmTarget)}
        title={
          confirmTarget?.kind === 'unpublish-lesson'
            ? 'Unpublish Lesson Revision'
            : confirmTarget?.kind === 'delete-lesson'
              ? 'Delete Lesson Revision'
              : 'Permanent Topic Deletion'
        }
        onClose={() => setConfirmTarget(null)}
      >
        {depsLoading ? (
          <LoadingState label="Checking learner dependencies..." />
        ) : deps && confirmTarget ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem', fontSize: '0.88rem' }}>
            <div style={{ display: 'flex', alignItems: 'flex-start', gap: '0.5rem', padding: '0.7rem', borderRadius: 'var(--radius-md)', background: confirmTarget.kind === 'unpublish-lesson' ? 'var(--color-info-bg)' : 'var(--color-warning-bg)' }}>
              {confirmTarget.kind === 'unpublish-lesson' ? <AlertTriangle size={18} /> : <ShieldAlert size={18} />}
              <div>
                <strong>{deps.title}</strong> {deps.revision ? `· Rev ${deps.revision}` : ''} · Status: <strong>{deps.status}</strong>
                <div style={{ marginTop: 4 }}>
                  Affected learners: <strong>{deps.affectedLearners}</strong> · Reversible:{' '}
                  <strong>{confirmTarget.kind === 'unpublish-lesson' ? 'Yes (can republish anytime)' : 'No (permanent)'}</strong>
                </div>
              </div>
            </div>

            {deps.blockers.length > 0 && confirmTarget.kind !== 'unpublish-lesson' ? (
              <div style={{ padding: '0.75rem', borderRadius: 'var(--radius-md)', background: 'var(--color-danger-bg)', color: 'var(--color-danger)' }}>
                <strong>Permanent deletion is blocked to protect learning history:</strong>
                <ul style={{ margin: '0.35rem 0 0', paddingLeft: '1.2rem' }}>
                  {deps.blockers.map((b) => (
                    <li key={b}>{b}</li>
                  ))}
                </ul>
                <div style={{ marginTop: '0.45rem' }}>
                  Please <strong>Archive</strong> or <strong>Unpublish</strong> this content instead.
                </div>
              </div>
            ) : null}

            <label style={{ display: 'flex', flexDirection: 'column', gap: '0.3rem' }}>
              <span>Reason (optional, recorded in audit log)</span>
              <input className="form-input" value={reason} onChange={(e) => setReason(e.target.value)} placeholder="e.g., Outdated draft replaced by newer upload" />
            </label>

            {confirmTarget.kind === 'delete-topic' && deps.canPermanentDelete ? (
              <label style={{ display: 'flex', flexDirection: 'column', gap: '0.3rem' }}>
                <span>
                  Type <strong>{confirmTarget.topic.title}</strong> to confirm permanent deletion:
                </span>
                <input className="form-input" value={typedConfirm} onChange={(e) => setTypedConfirm(e.target.value)} placeholder={confirmTarget.topic.title} />
              </label>
            ) : null}

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
              <button type="button" className="btn btn-secondary" onClick={() => setConfirmTarget(null)}>Cancel</button>
              <button
                type="button"
                className={confirmTarget.kind === 'unpublish-lesson' ? 'btn btn-primary' : 'btn btn-danger'}
                disabled={
                  executing
                  || (confirmTarget.kind !== 'unpublish-lesson' && !deps.canPermanentDelete)
                  || (confirmTarget.kind === 'delete-topic' && typedConfirm.trim().toLowerCase() !== confirmTarget.topic.title.trim().toLowerCase())
                }
                onClick={() => void handleConfirmExecute()}
              >
                {executing
                  ? 'Working...'
                  : confirmTarget.kind === 'unpublish-lesson'
                    ? 'Confirm Unpublish'
                    : 'Confirm Permanent Delete'}
              </button>
            </div>
          </div>
        ) : null}
      </Modal>
    </div>
  );
}
