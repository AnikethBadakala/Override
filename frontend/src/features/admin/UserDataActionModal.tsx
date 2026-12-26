import { useEffect, useState, type FormEvent } from 'react';
import { AlertTriangle, RotateCcw, ShieldAlert, Trash2 } from 'lucide-react';
import type { AdminUserSummary } from '../../types';
import { LoadingState, Modal } from '../../components/SharedUI';
import {
  executeDeleteUser,
  executeResetLearningData,
  previewDeleteUser,
  previewResetLearningData,
  type DestructiveUserActionResult,
  type UserDataImpactPreview,
} from './userDataApi';

export type UserDataActionMode = 'reset' | 'delete';

interface UserDataActionModalProps {
  open: boolean;
  mode: UserDataActionMode;
  targetUser: AdminUserSummary | null;
  onClose: () => void;
  onCompleted: (result: DestructiveUserActionResult, targetName: string) => void;
}

export function UserDataActionModal({
  open,
  mode,
  targetUser,
  onClose,
  onCompleted,
}: UserDataActionModalProps) {
  const [preview, setPreview] = useState<UserDataImpactPreview | null>(null);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [reason, setReason] = useState('');
  const [confirmName, setConfirmName] = useState('');
  const [acknowledged, setAcknowledged] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);

  useEffect(() => {
    if (!open || !targetUser) {
      setPreview(null);
      setReason('');
      setConfirmName('');
      setAcknowledged(false);
      setLoadError(null);
      setSubmitError(null);
      return;
    }

    const controller = new AbortController();
    setLoading(true);
    setLoadError(null);
    setPreview(null);
    setReason('');
    setConfirmName('');
    setAcknowledged(false);
    setSubmitError(null);

    const loader = mode === 'reset' ? previewResetLearningData : previewDeleteUser;
    loader(targetUser.id, controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) setPreview(data);
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setLoadError(err instanceof Error ? err.message : 'Unable to load impact preview.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [open, mode, targetUser]);

  if (!targetUser) return null;

  const isDelete = mode === 'delete';
  const expectedName = targetUser.displayName.trim();
  const nameMatches = confirmName.trim() === expectedName;
  const canSubmit =
    Boolean(preview?.canProceed) &&
    reason.trim().length > 0 &&
    nameMatches &&
    acknowledged &&
    !submitting;

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!canSubmit) return;
    setSubmitting(true);
    setSubmitError(null);
    try {
      const result = isDelete
        ? await executeDeleteUser(targetUser.id, confirmName.trim(), reason.trim())
        : await executeResetLearningData(targetUser.id, confirmName.trim(), reason.trim());
      onCompleted(result, targetUser.displayName);
      onClose();
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'Operation failed.');
    } finally {
      setSubmitting(false);
    }
  };

  const c = preview?.willDelete;
  const shared = preview?.sharedReferencesPreserved;
  const sharedTotal = shared
    ? shared.publishedLessons +
      shared.publishedProjectRevisions +
      shared.uploadedProjectPackages +
      shared.importHistoryRecords +
      shared.reviewedSuggestions +
      shared.auditLogsAuthored
    : 0;

  return (
    <Modal
      open={open}
      title={isDelete ? 'Permanently Delete User Account' : 'Reset User Learning Data'}
      onClose={submitting ? () => {} : onClose}
    >
      <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
        <div
          style={{
            display: 'flex',
            gap: '0.7rem',
            padding: '0.85rem 1rem',
            borderRadius: 'var(--radius-md)',
            background: isDelete ? 'var(--color-danger-bg)' : 'var(--color-warning-bg)',
            border: `1px solid ${isDelete ? 'rgba(220, 38, 38, 0.35)' : 'rgba(217, 119, 6, 0.35)'}`,
            color: isDelete ? 'var(--color-danger)' : 'var(--color-warning)',
            fontSize: '0.86rem',
          }}
        >
          {isDelete ? <ShieldAlert size={20} style={{ flexShrink: 0 }} /> : <AlertTriangle size={20} style={{ flexShrink: 0 }} />}
          <div>
            <strong>{isDelete ? 'Irreversible Account Deletion' : 'Irreversible Learning Data Reset'}</strong>
            <p style={{ marginTop: '0.2rem', color: 'var(--color-text)' }}>
              {isDelete
                ? `This permanently deletes "${targetUser.displayName}", revokes all active sessions immediately, and removes all personal learning and private assessment data. Shared content authored by this account is preserved with author references detached.`
                : `This clears all learning progress, XP, streaks, bookmarks, notes, AI Project Lab progress, and independent assessments for "${targetUser.displayName}". Their account, Access ID, and role remain intact so they can keep signing in like a new learner.`}
            </p>
          </div>
        </div>

        {loading ? <LoadingState label="Calculating server-side impact preview..." /> : null}

        {loadError ? (
          <div className="admin-inline-error" role="alert">
            {loadError}
          </div>
        ) : null}

        {preview && !preview.canProceed ? (
          <div className="admin-inline-error" role="alert">
            <strong>Action blocked:</strong> {preview.blockReason}
          </div>
        ) : null}

        {preview && c ? (
          <form onSubmit={(e) => void handleSubmit(e)} style={{ display: 'flex', flexDirection: 'column', gap: '0.95rem' }}>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(145px, 1fr))',
                gap: '0.55rem',
                padding: '0.85rem',
                borderRadius: 'var(--radius-md)',
                background: 'var(--color-surface-subtle)',
                border: '1px solid var(--color-border)',
                fontSize: '0.82rem',
              }}
            >
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Topic Progress</div>
                <strong className="tabular-nums">{c.topicProgress}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Section Completions</div>
                <strong className="tabular-nums">{c.sectionProgress}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Bookmarks (Lib / Lab)</div>
                <strong className="tabular-nums">{c.bookmarks + c.projectBookmarks}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Personal Notes</div>
                <strong className="tabular-nums">{c.personalNotes}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Lesson Assessments</div>
                <strong className="tabular-nums">{c.lessonAssessmentAttempts}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Uploaded Assessments</div>
                <strong className="tabular-nums">{c.independentAssessments}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Assessment Attempts</div>
                <strong className="tabular-nums">{c.independentAssessmentAttempts}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Project Progress</div>
                <strong className="tabular-nums">{c.projectEnrollments + c.projectTaskProgress}</strong>
              </div>
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Activity / XP / Eng.</div>
                <strong className="tabular-nums">{c.userActivity + c.xpTransactions + c.engagementDaily}</strong>
              </div>
              {isDelete ? (
                <div>
                  <div style={{ color: 'var(--color-text-muted)' }}>Sessions to Revoke</div>
                  <strong className="tabular-nums">{c.activeSessions}</strong>
                </div>
              ) : null}
              <div>
                <div style={{ color: 'var(--color-text-muted)' }}>Total Records Affected</div>
                <strong className="tabular-nums" style={{ color: isDelete ? 'var(--color-danger)' : 'var(--color-warning)' }}>
                  {c.totalRecords}
                </strong>
              </div>
            </div>

            {sharedTotal > 0 && isDelete ? (
              <p style={{ fontSize: '0.8rem', color: 'var(--color-text-secondary)' }}>
                <strong>{sharedTotal}</strong> shared reference(s) (published lessons, projects, packages, imports, or audit logs) will be safely detached/anonymized and preserved.
              </p>
            ) : null}

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: '0.75rem', fontSize: '0.8rem' }}>
              <div style={{ padding: '0.7rem 0.85rem', borderRadius: 'var(--radius-md)', border: '1px solid var(--color-divider)' }}>
                <strong style={{ display: 'block', marginBottom: '0.35rem', color: 'var(--color-danger)' }}>
                  Will Be Deleted
                </strong>
                <ul style={{ margin: 0, paddingLeft: '1.1rem', display: 'flex', flexDirection: 'column', gap: '0.2rem' }}>
                  {preview.deletedCategories.map((item) => (
                    <li key={item}>{item}</li>
                  ))}
                </ul>
              </div>
              <div style={{ padding: '0.7rem 0.85rem', borderRadius: 'var(--radius-md)', border: '1px solid var(--color-divider)' }}>
                <strong style={{ display: 'block', marginBottom: '0.35rem', color: 'var(--color-success)' }}>
                  Will Be Preserved
                </strong>
                <ul style={{ margin: 0, paddingLeft: '1.1rem', display: 'flex', flexDirection: 'column', gap: '0.2rem' }}>
                  {preview.preservedItems.map((item) => (
                    <li key={item}>{item}</li>
                  ))}
                </ul>
              </div>
            </div>

            <div className="admin-form-field">
              <label htmlFor="destructive-reason">
                Administrative reason <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <textarea
                id="destructive-reason"
                className="input-field"
                rows={2}
                maxLength={500}
                required
                disabled={!preview.canProceed || submitting}
                placeholder="Document why this action is being performed (stored in minimal audit log)."
                value={reason}
                onChange={(e) => setReason(e.target.value)}
              />
            </div>

            <div className="admin-form-field">
              <label htmlFor="destructive-confirm-name">
                Type <code>{expectedName}</code> to confirm <span style={{ color: 'var(--color-danger)' }}>*</span>
              </label>
              <input
                id="destructive-confirm-name"
                type="text"
                className="input-field"
                required
                autoComplete="off"
                disabled={!preview.canProceed || submitting}
                placeholder={expectedName}
                value={confirmName}
                onChange={(e) => setConfirmName(e.target.value)}
              />
            </div>

            <label style={{ display: 'flex', alignItems: 'flex-start', gap: '0.5rem', fontSize: '0.84rem', cursor: 'pointer' }}>
              <input
                type="checkbox"
                checked={acknowledged}
                disabled={!preview.canProceed || submitting}
                onChange={(e) => setAcknowledged(e.target.checked)}
                style={{ marginTop: '0.2rem' }}
              />
              <span>
                I understand this action is irreversible and distinct from Delete Content (which deletes educational content while preserving learner history).
              </span>
            </label>

            {submitError ? (
              <div className="admin-inline-error" role="alert">
                {submitError}
              </div>
            ) : null}

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.55rem', paddingTop: '0.25rem' }}>
              <button type="button" className="btn btn-secondary" onClick={onClose} disabled={submitting}>
                Cancel
              </button>
              <button
                type="submit"
                className="btn btn-danger"
                disabled={!canSubmit}
              >
                {isDelete ? <Trash2 size={14} /> : <RotateCcw size={14} />}
                {submitting
                  ? isDelete
                    ? 'Deleting User...'
                    : 'Resetting Data...'
                  : isDelete
                    ? 'Permanently Delete User'
                    : 'Reset Learning Data'}
              </button>
            </div>
          </form>
        ) : null}
      </div>
    </Modal>
  );
}
