import { useCallback, useEffect, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Eye,
  History,
  Power,
  RotateCcw,
  Save,
  Send,
  ShieldCheck,
} from 'lucide-react';
import { LoadingState, Modal, Toast } from '../../components/SharedUI';
import {
  fetchAdminPromptDetail,
  fetchAdminPrompts,
  previewAdminPrompt,
  publishAdminPromptRevision,
  restoreAdminPromptRevision,
  saveAdminPromptDraft,
  setAdminPromptStatus,
  validateAdminPrompt,
} from '../assessments/promptApi';
import type {
  AdminPromptRevision,
  AdminPromptTemplateDetail,
  AdminPromptTemplateSummary,
  PromptPreviewResponse,
  PromptValidationResult,
} from '../assessments/promptTypes';
import type { AssessmentCategory } from '../assessments/assessmentTypes';

export function AssessmentPromptsAdmin() {
  const [templates, setTemplates] = useState<AdminPromptTemplateSummary[]>([]);
  const [loading, setLoading] = useState(true);
  const [selectedCategory, setSelectedCategory] = useState<AssessmentCategory | null>(null);
  const [detail, setDetail] = useState<AdminPromptTemplateDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  // Editor state
  const [editName, setEditName] = useState('');
  const [editDescription, setEditDescription] = useState('');
  const [editContent, setEditContent] = useState('');
  const [changeSummary, setChangeSummary] = useState('');
  const [validation, setValidation] = useState<PromptValidationResult | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  // Sample preview modal
  const [previewOpen, setPreviewOpen] = useState(false);
  const [previewData, setPreviewData] = useState<PromptPreviewResponse | null>(null);
  const [sampleSubject, setSampleSubject] = useState('Entity Framework Core');
  const [sampleDifficulty, setSampleDifficulty] = useState('Intermediate');
  const [sampleExp, setSampleExp] = useState('4');
  const [sampleCount, setSampleCount] = useState('10');
  const [sampleLang, setSampleLang] = useState('C# / .NET');
  const [sampleFocus, setSampleFocus] = useState('Change tracking, migrations, query performance');

  const loadList = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const list = await fetchAdminPrompts(signal);
      setTemplates(list);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Unable to load assessment prompt templates.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadList(controller.signal);
    return () => controller.abort();
  }, [loadList]);

  const openEditor = async (category: AssessmentCategory) => {
    setSelectedCategory(category);
    setDetailLoading(true);
    setValidation(null);
    setChangeSummary('');
    try {
      const d = await fetchAdminPromptDetail(category);
      setDetail(d);
      setEditName(d.name);
      setEditDescription(d.description ?? '');
      const initialRev =
        d.revisions.find((r) => r.id === d.activeRevisionId) ?? d.revisions[0];
      setEditContent(initialRev?.templateContent ?? '');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Failed to load template details.');
    } finally {
      setDetailLoading(false);
    }
  };

  const handleValidate = async () => {
    if (!selectedCategory) return;
    setBusy('validate');
    try {
      const res = await validateAdminPrompt(selectedCategory, editContent);
      setValidation(res);
      setToastMsg(res.isValid ? 'Template passed validation.' : 'Validation found issues.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Validation failed.');
    } finally {
      setBusy(null);
    }
  };

  const handlePreview = async () => {
    if (!selectedCategory) return;
    setBusy('preview');
    try {
      const res = await previewAdminPrompt(selectedCategory, editContent, {
        subject: sampleSubject,
        difficulty: sampleDifficulty,
        experienceYears: sampleExp,
        questionCount: Number(sampleCount) || 10,
        programmingLanguage: sampleLang,
        focusAreas: sampleFocus,
      });
      setValidation(res.validation);
      setPreviewData(res);
      setPreviewOpen(true);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Preview failed.');
    } finally {
      setBusy(null);
    }
  };

  const handleSaveDraft = async () => {
    if (!selectedCategory) return;
    setBusy('draft');
    try {
      const res = await saveAdminPromptDraft(selectedCategory, {
        name: editName,
        description: editDescription,
        templateContent: editContent,
        changeSummary: changeSummary || undefined,
      });
      setValidation(res.validation);
      setChangeSummary('');
      setToastMsg(`Saved Draft Revision ${res.revision.revisionNumber}.`);
      const d = await fetchAdminPromptDetail(selectedCategory);
      setDetail(d);
      void loadList();
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to save draft.');
    } finally {
      setBusy(null);
    }
  };

  const handlePublish = async (rev: AdminPromptRevision, isRestore: boolean) => {
    if (!selectedCategory) return;
    setBusy(`pub-${rev.id}`);
    try {
      if (isRestore) {
        await restoreAdminPromptRevision(selectedCategory, rev.id);
        setToastMsg(`Restored and published Revision ${rev.revisionNumber}.`);
      } else {
        await publishAdminPromptRevision(selectedCategory, rev.id);
        setToastMsg(`Published Revision ${rev.revisionNumber}. Now live for learners.`);
      }
      const d = await fetchAdminPromptDetail(selectedCategory);
      setDetail(d);
      void loadList();
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Publish failed.');
    } finally {
      setBusy(null);
    }
  };

  const handleToggleActive = async (cat: AssessmentCategory, currentlyActive: boolean) => {
    setBusy(`toggle-${cat}`);
    try {
      await setAdminPromptStatus(cat, !currentlyActive);
      setToastMsg(!currentlyActive ? 'Template activated.' : 'Template deactivated.');
      void loadList();
      if (selectedCategory === cat) {
        const d = await fetchAdminPromptDetail(cat);
        setDetail(d);
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Status update failed.');
    } finally {
      setBusy(null);
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
      <div className="bento-card" style={{ padding: '1.25rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem', marginBottom: '1rem' }}>
          <div>
            <h2 style={{ margin: 0, fontSize: '1.1rem' }}>Assessment Prompt Templates</h2>
            <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
              Manage the three external-AI prompt templates (MCQ, Code Snippets, Scenario-Based).
              Changes publish live without redeployment. Previous revisions remain available for rollback.
            </p>
          </div>
        </div>

        {loading ? (
          <LoadingState label="Loading prompt templates..." />
        ) : (
          <div className="table-scroll">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Template Name</th>
                  <th>Category</th>
                  <th>Status</th>
                  <th>Current Revision</th>
                  <th>Last Updated</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {templates.map((t) => (
                  <tr key={t.id}>
                    <td style={{ fontWeight: 600 }}>{t.name}</td>
                    <td><span className="badge badge-neutral">{t.categoryLabel}</span></td>
                    <td>
                      <span
                        className={`badge ${
                          t.publicationStatus === 'Published'
                            ? 'badge-success'
                            : t.publicationStatus === 'Inactive'
                              ? 'badge-danger'
                              : 'badge-peach'
                        }`}
                      >
                        {t.publicationStatus}
                      </span>
                    </td>
                    <td>
                      {t.activeRevisionNumber ? `Rev ${t.activeRevisionNumber}` : 'None'}{' '}
                      <span className="stat-subtext">({t.revisionCount} total)</span>
                    </td>
                    <td>{new Date(t.updatedAtUtc).toLocaleDateString()}</td>
                    <td>
                      <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                        <button
                          type="button"
                          className="btn btn-secondary"
                          onClick={() => void openEditor(t.category)}
                        >
                          Edit / Revisions
                        </button>
                        <button
                          type="button"
                          className="btn btn-ghost"
                          disabled={busy === `toggle-${t.category}`}
                          onClick={() => void handleToggleActive(t.category, t.isActive)}
                          title={t.isActive ? 'Deactivate template' : 'Activate template'}
                        >
                          <Power size={15} /> {t.isActive ? 'Deactivate' : 'Activate'}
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

      {/* Editor & Revision History */}
      {selectedCategory ? (
        <div className="bento-card" style={{ padding: '1.25rem', display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          {detailLoading || !detail ? (
            <LoadingState label="Loading template editor..." />
          ) : (
            <>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
                <div>
                  <h3 style={{ margin: 0, fontSize: '1.05rem' }}>
                    Editing: {detail.categoryLabel}
                  </h3>
                  <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
                    Required placeholders:{' '}
                    {detail.requiredPlaceholders.map((p) => (
                      <code key={p} style={{ marginRight: '0.4rem' }}>{`{{${p}}}`}</code>
                    ))}
                  </p>
                </div>
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                  <button type="button" className="btn btn-secondary" disabled={busy !== null} onClick={() => void handleValidate()}>
                    <ShieldCheck size={15} /> Validate
                  </button>
                  <button type="button" className="btn btn-secondary" disabled={busy !== null} onClick={() => void handlePreview()}>
                    <Eye size={15} /> Preview Populated
                  </button>
                  <button type="button" className="btn btn-primary" disabled={busy !== null} onClick={() => void handleSaveDraft()}>
                    <Save size={15} /> Save Draft Revision
                  </button>
                </div>
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
                <div className="form-field">
                  <label className="form-label">Template Name</label>
                  <input className="form-input" value={editName} onChange={(e) => setEditName(e.target.value)} maxLength={150} />
                </div>
                <div className="form-field">
                  <label className="form-label">Change Summary</label>
                  <input
                    className="form-input"
                    placeholder="Briefly describe what changed in this revision"
                    value={changeSummary}
                    onChange={(e) => setChangeSummary(e.target.value)}
                    maxLength={500}
                  />
                </div>
              </div>

              <div className="form-field">
                <label className="form-label">Description</label>
                <input
                  className="form-input"
                  value={editDescription}
                  onChange={(e) => setEditDescription(e.target.value)}
                  maxLength={1000}
                />
              </div>

              <div className="form-field">
                <label className="form-label">Template Content (plain text — literal JSON braces are safe)</label>
                <textarea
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

              {/* Revision History */}
              <div>
                <h4 style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', marginBottom: '0.6rem' }}>
                  <History size={16} /> Revision History
                </h4>
                <div className="table-scroll">
                  <table className="data-table">
                    <thead>
                      <tr>
                        <th>Revision</th>
                        <th>Status</th>
                        <th>Change Summary</th>
                        <th>Created</th>
                        <th>Actions</th>
                      </tr>
                    </thead>
                    <tbody>
                      {detail.revisions.map((rev) => (
                        <tr key={rev.id}>
                          <td style={{ fontWeight: 600 }}>Rev {rev.revisionNumber}</td>
                          <td>
                            <span
                              className={`badge ${
                                rev.isActivePublished
                                  ? 'badge-success'
                                  : rev.status === 'Draft'
                                    ? 'badge-peach'
                                    : 'badge-neutral'
                              }`}
                            >
                              {rev.isActivePublished ? 'Active Published' : rev.status}
                            </span>
                          </td>
                          <td>{rev.changeSummary || '—'}</td>
                          <td>{new Date(rev.createdAtUtc).toLocaleString()}</td>
                          <td>
                            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                              <button
                                type="button"
                                className="btn btn-ghost"
                                onClick={() => setEditContent(rev.templateContent)}
                              >
                                Load into Editor
                              </button>
                              {!rev.isActivePublished ? (
                                <button
                                  type="button"
                                  className="btn btn-secondary"
                                  disabled={busy !== null}
                                  onClick={() => void handlePublish(rev, rev.status === 'Archived')}
                                >
                                  {rev.status === 'Archived' ? <RotateCcw size={14} /> : <Send size={14} />}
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
            </>
          )}
        </div>
      ) : null}

      {/* Sample Populated Preview Modal */}
      <Modal
        open={previewOpen}
        title="Populated Prompt Preview (Sample Inputs)"
        onClose={() => setPreviewOpen(false)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: '0.5rem' }}>
            <input className="form-input" placeholder="Subject" value={sampleSubject} onChange={(e) => setSampleSubject(e.target.value)} />
            <input className="form-input" placeholder="Difficulty" value={sampleDifficulty} onChange={(e) => setSampleDifficulty(e.target.value)} />
            <input className="form-input" placeholder="Exp years" value={sampleExp} onChange={(e) => setSampleExp(e.target.value)} />
            <input className="form-input" placeholder="Question count" value={sampleCount} onChange={(e) => setSampleCount(e.target.value)} />
            <input className="form-input" placeholder="Language" value={sampleLang} onChange={(e) => setSampleLang(e.target.value)} />
            <input className="form-input" placeholder="Focus areas" value={sampleFocus} onChange={(e) => setSampleFocus(e.target.value)} />
          </div>
          <button type="button" className="btn btn-secondary" onClick={() => void handlePreview()}>
            Re-render Sample Preview
          </button>
          {previewData && previewData.unresolvedPlaceholders.length > 0 ? (
            <div className="validation-box validation-error">
              Unresolved placeholders: {previewData.unresolvedPlaceholders.join(', ')}
            </div>
          ) : null}
          <pre className="prompt-preview-box" style={{ maxHeight: '55vh' }}>
            {previewData?.renderedPrompt ?? ''}
          </pre>
        </div>
      </Modal>

      {toastMsg ? <Toast message={toastMsg} onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
