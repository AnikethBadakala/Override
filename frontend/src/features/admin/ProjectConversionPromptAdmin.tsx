import { useCallback, useEffect, useState } from 'react';
import { AlertTriangle, CheckCircle2, History, RotateCcw, Save, Send, ShieldCheck } from 'lucide-react';
import { LoadingState } from '../../components/SharedUI';
import {
  fetchAdminProjectConversionPrompt,
  publishAdminProjectConversionPromptRevision,
  restoreAdminProjectConversionPromptRevision,
  saveAdminProjectConversionPromptDraft,
  validateAdminProjectConversionPrompt,
} from '../projects/projectApi';
import type { AdminProjectConversionPromptDetail } from '../projects/projectTypes';
import type { PromptValidationResult } from '../assessments/promptTypes';

export function ProjectConversionPromptAdmin({ onNotify }: { onNotify: (msg: string) => void }) {
  const [detail, setDetail] = useState<AdminProjectConversionPromptDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [editName, setEditName] = useState('');
  const [editDescription, setEditDescription] = useState('');
  const [editContent, setEditContent] = useState('');
  const [changeSummary, setChangeSummary] = useState('');
  const [validation, setValidation] = useState<PromptValidationResult | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const loadDetail = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const d = await fetchAdminProjectConversionPrompt(signal);
      setDetail(d);
      setEditName(d.name);
      setEditDescription(d.description ?? '');
      const active = d.revisions.find((r) => r.id === d.activeRevisionId) ?? d.revisions[0];
      setEditContent(active?.templateContent ?? '');
    } catch (err) {
      if (!signal?.aborted) {
        onNotify(err instanceof Error ? err.message : 'Unable to load conversion prompt template.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [onNotify]);

  useEffect(() => {
    const controller = new AbortController();
    void loadDetail(controller.signal);
    return () => controller.abort();
  }, [loadDetail]);

  const handleValidate = async () => {
    setBusy('validate');
    try {
      const res = await validateAdminProjectConversionPrompt(editContent);
      setValidation(res);
      onNotify(res.isValid ? 'Conversion prompt template passed validation.' : 'Validation found issues.');
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Validation failed.');
    } finally {
      setBusy(null);
    }
  };

  const handleSaveDraft = async () => {
    setBusy('draft');
    try {
      const res = await saveAdminProjectConversionPromptDraft({
        name: editName,
        description: editDescription,
        templateContent: editContent,
        changeSummary: changeSummary || undefined,
      });
      setValidation(res.validation);
      setChangeSummary('');
      onNotify(`Saved Draft Revision ${res.revision.revisionNumber}.`);
      await loadDetail();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Failed to save draft revision.');
    } finally {
      setBusy(null);
    }
  };

  const handlePublish = async (revId: string, revNumber: number, isRestore: boolean) => {
    setBusy(revId);
    try {
      if (isRestore) {
        await restoreAdminProjectConversionPromptRevision(revId);
        onNotify(`Restored and published Revision ${revNumber}.`);
      } else {
        await publishAdminProjectConversionPromptRevision(revId);
        onNotify(`Published Revision ${revNumber}. Now live for learners.`);
      }
      await loadDetail();
    } catch (err) {
      onNotify(err instanceof Error ? err.message : 'Publish failed.');
    } finally {
      setBusy(null);
    }
  };

  if (loading || !detail) {
    return <LoadingState label="Loading project conversion prompt template..." />;
  }

  return (
    <section className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
        <div>
          <h2 style={{ margin: 0, fontSize: '1.08rem' }}>Project Conversion Prompt Template</h2>
          <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
            Required placeholders:{' '}
            {detail.requiredPlaceholders.map((p) => (
              <code key={p} style={{ marginRight: '0.35rem' }}>{`{{${p}}}`}</code>
            ))}
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap' }}>
          <button type="button" className="btn btn-secondary" disabled={busy !== null} onClick={() => void handleValidate()}>
            <ShieldCheck size={14} /> Validate
          </button>
          <button type="button" className="btn btn-primary" disabled={busy !== null} onClick={() => void handleSaveDraft()}>
            <Save size={14} /> Save Draft
          </button>
        </div>
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: '0.75rem' }}>
        <div className="form-field">
          <label className="form-label" htmlFor="pcp-admin-name">Template Name</label>
          <input id="pcp-admin-name" className="form-input" value={editName} onChange={(e) => setEditName(e.target.value)} maxLength={150} />
        </div>
        <div className="form-field">
          <label className="form-label" htmlFor="pcp-admin-summary">Change Summary</label>
          <input
            id="pcp-admin-summary"
            className="form-input"
            placeholder="Describe what changed in this revision"
            value={changeSummary}
            onChange={(e) => setChangeSummary(e.target.value)}
            maxLength={500}
          />
        </div>
      </div>

      <div className="form-field">
        <label className="form-label" htmlFor="pcp-admin-desc">Description</label>
        <input id="pcp-admin-desc" className="form-input" value={editDescription} onChange={(e) => setEditDescription(e.target.value)} maxLength={1000} />
      </div>

      <div className="form-field">
        <label className="form-label" htmlFor="pcp-admin-content">Template Content (plain text)</label>
        <textarea
          id="pcp-admin-content"
          className="form-input"
          rows={16}
          style={{ fontFamily: 'var(--font-mono, ui-monospace, monospace)', fontSize: '0.84rem', lineHeight: 1.5 }}
          value={editContent}
          onChange={(e) => setEditContent(e.target.value)}
        />
      </div>

      {validation ? (
        <div className={`validation-box ${validation.isValid ? 'validation-success' : 'validation-error'}`}>
          <div style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontWeight: 600 }}>
            {validation.isValid ? <CheckCircle2 size={16} /> : <AlertTriangle size={16} />}
            {validation.isValid ? 'Template is valid and eligible for publication.' : 'Validation issues detected'}
          </div>
          {validation.errors.length > 0 ? (
            <ul style={{ margin: '0.4rem 0 0 1.2rem', padding: 0 }}>
              {validation.errors.map((e, i) => (
                <li key={`${e.code}-${i}`}><strong>{e.code}:</strong> {e.message}</li>
              ))}
            </ul>
          ) : null}
        </div>
      ) : null}

      <div>
        <h3 style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontSize: '0.96rem', marginBottom: '0.5rem' }}>
          <History size={15} /> Revision History
        </h3>
        <div className="data-table-wrap">
          <table className="data-table">
            <thead>
              <tr>
                <th>Rev</th>
                <th>Status</th>
                <th>Summary</th>
                <th>Updated</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {detail.revisions.map((rev) => (
                <tr key={rev.id}>
                  <td><strong>Rev {rev.revisionNumber}</strong></td>
                  <td>
                    <span className={`badge ${rev.isActivePublished ? 'badge-success' : rev.status === 'Draft' ? 'badge-peach' : 'badge-neutral'}`}>
                      {rev.isActivePublished ? 'Active Published' : rev.status}
                    </span>
                  </td>
                  <td>{rev.changeSummary || '—'}</td>
                  <td>{new Date(rev.updatedAtUtc).toLocaleString()}</td>
                  <td>
                    <div style={{ display: 'flex', gap: '0.35rem', flexWrap: 'wrap' }}>
                      <button type="button" className="btn btn-secondary" onClick={() => setEditContent(rev.templateContent)}>
                        Load
                      </button>
                      {!rev.isActivePublished ? (
                        <button
                          type="button"
                          className="btn btn-primary"
                          disabled={busy !== null}
                          onClick={() => void handlePublish(rev.id, rev.revisionNumber, rev.status === 'Archived')}
                        >
                          {rev.status === 'Archived' ? <RotateCcw size={13} /> : <Send size={13} />}
                          {rev.status === 'Archived' ? 'Restore & Publish' : 'Publish'}
                        </button>
                      ) : null}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </section>
  );
}
