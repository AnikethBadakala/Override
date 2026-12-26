import { useCallback, useEffect, useRef, useState, type ChangeEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  CheckCircle2,
  ClipboardCheck,
  Code2,
  FileJson,
  MessageSquareText,
  Play,
  Plus,
  Search,
  Sparkles,
  Trash2,
  Upload,
  X,
} from 'lucide-react';
import { EmptyState, LoadingState, Modal, Toast } from '../../components/SharedUI';
import {
  AssessmentApiError,
  fetchAssessments,
  fetchPersonalAssessmentAnalytics,
  removeAssessment,
  startAssessmentAttempt,
  uploadAssessmentJson,
  validateAssessmentJson,
} from './assessmentApi';
import { formatCategoryLabel } from './AssessmentContentParts';
import { AssessmentHistoryView } from './AssessmentHistoryView';
import type {
  AssessmentCategory,
  AssessmentPreviewResponse,
  AssessmentValidationIssue,
  IndependentAssessmentSummary,
  PersonalAssessmentAnalytics,
} from './assessmentTypes';
import './assessments.css';

type PageTab = 'library' | 'history';

const CATEGORIES: {
  id: AssessmentCategory;
  title: string;
  description: string;
  icon: typeof ClipboardCheck;
}[] = [
  {
    id: 'mcq',
    title: 'MCQ',
    description: 'Single-choice and multiple-choice questions for conceptual checks and technical interviews.',
    icon: ClipboardCheck,
  },
  {
    id: 'code_snippets',
    title: 'Code Snippets',
    description: 'Predict output, spot bugs, and analyze performance with syntax-highlighted code blocks.',
    icon: Code2,
  },
  {
    id: 'scenario_based',
    title: 'Scenario-Based',
    description: 'Real-world architecture, incident, and design scenarios with manual self-evaluation.',
    icon: MessageSquareText,
  },
];

export function AssessmentsPage() {
  const navigate = useNavigate();
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [activeTab, setActiveTab] = useState<PageTab>('library');
  const [selectedCategoryFilter, setSelectedCategoryFilter] = useState<AssessmentCategory | ''>('');
  const [search, setSearch] = useState('');
  const [assessments, setAssessments] = useState<IndependentAssessmentSummary[]>([]);
  const [analytics, setAnalytics] = useState<PersonalAssessmentAnalytics | null>(null);
  const [loading, setLoading] = useState(true);
  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  // Create Assessment modal state
  const [createOpen, setCreateOpen] = useState(false);
  const [createCategory, setCreateCategory] = useState<AssessmentCategory>('mcq');
  const [subjectName, setSubjectName] = useState('');
  const [fileName, setFileName] = useState('');
  const [rawJson, setRawJson] = useState('');
  const [validating, setValidating] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [preview, setPreview] = useState<AssessmentPreviewResponse | null>(null);
  const [validationErrors, setValidationErrors] = useState<AssessmentValidationIssue[]>([]);
  const [uploadError, setUploadError] = useState<string | null>(null);

  // Remove confirmation modal
  const [removeTarget, setRemoveTarget] = useState<IndependentAssessmentSummary | null>(null);
  const [removing, setRemoving] = useState(false);

  const loadData = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    try {
      const [list, stats] = await Promise.all([
        fetchAssessments(
          {
            category: selectedCategoryFilter || undefined,
            search: search.trim() || undefined,
          },
          signal,
        ),
        fetchPersonalAssessmentAnalytics(signal),
      ]);
      setAssessments(list);
      setAnalytics(stats);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Unable to load assessments.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [selectedCategoryFilter, search]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void loadData(controller.signal), 150);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [loadData]);

  const openCreateModal = (cat?: AssessmentCategory) => {
    setCreateCategory(cat ?? (selectedCategoryFilter || 'mcq'));
    setSubjectName('');
    setFileName('');
    setRawJson('');
    setPreview(null);
    setValidationErrors([]);
    setUploadError(null);
    setCreateOpen(true);
  };

  const handleFileSelected = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;

    setPreview(null);
    setValidationErrors([]);
    setUploadError(null);

    if (!file.name.toLowerCase().endsWith('.json')) {
      setUploadError('Only .json assessment files are supported.');
      return;
    }

    if (file.size > 2 * 1024 * 1024) {
      setUploadError('Assessment file exceeds the 2 MB maximum size.');
      return;
    }

    try {
      const text = await file.text();
      setFileName(file.name);
      setRawJson(text);
    } catch {
      setUploadError('Unable to read the selected file.');
    }
  };

  const handleValidate = async () => {
    setUploadError(null);
    setValidationErrors([]);
    setPreview(null);

    if (!subjectName.trim()) {
      setUploadError('Please enter a mandatory Subject / Topic Name before validating.');
      return;
    }
    if (!rawJson.trim()) {
      setUploadError('Please upload an assessment JSON file.');
      return;
    }

    setValidating(true);
    try {
      const res = await validateAssessmentJson(subjectName.trim(), createCategory, rawJson);
      setPreview(res);
      setValidationErrors(res.errors);
    } catch (err) {
      if (err instanceof AssessmentApiError) {
        setUploadError(err.message);
        setValidationErrors(err.errors);
      } else {
        setUploadError(err instanceof Error ? err.message : 'Validation failed.');
      }
    } finally {
      setValidating(false);
    }
  };

  const handleUploadAndStart = async (startImmediately: boolean) => {
    if (!preview?.isValid) return;
    setUploading(true);
    setUploadError(null);
    try {
      const created = await uploadAssessmentJson(subjectName.trim(), createCategory, rawJson);
      setCreateOpen(false);
      if (startImmediately) {
        const ws = await startAssessmentAttempt(created.id);
        navigate(`/assessments/attempts/${ws.attemptId}`);
      } else {
        setToastMsg(`Uploaded "${created.title}" under ${created.subjectName}.`);
        void loadData();
      }
    } catch (err) {
      if (err instanceof AssessmentApiError) {
        setUploadError(err.message);
        setValidationErrors(err.errors);
      } else {
        setUploadError(err instanceof Error ? err.message : 'Upload failed.');
      }
    } finally {
      setUploading(false);
    }
  };

  const handleStartNew = async (id: string) => {
    setBusyId(id);
    try {
      const ws = await startAssessmentAttempt(id);
      navigate(`/assessments/attempts/${ws.attemptId}`);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to start assessment.');
    } finally {
      setBusyId(null);
    }
  };

  const handleConfirmRemove = async () => {
    if (!removeTarget) return;
    setRemoving(true);
    try {
      await removeAssessment(removeTarget.id);
      setAssessments((prev) => prev.filter((a) => a.id !== removeTarget.id));
      setToastMsg(`Removed "${removeTarget.title}" from your uploaded list. Past attempt history is preserved.`);
      setRemoveTarget(null);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to remove assessment.');
    } finally {
      setRemoving(false);
    }
  };

  const resumable = assessments.filter((a) => a.activeAttemptId);

  return (
    <div className="assessments-page">
      <header className="page-header">
        <div>
          <h1>Assessments</h1>
          <p className="page-subtitle">
            Private, independent self-assessments for technical interviews, code analysis, and system design.
            Isolated from Knowledge Library XP and streaks.
          </p>
        </div>
        <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <Link to="/assessments/prompts" className="btn btn-secondary">
            <Sparkles size={16} /> Generate Assessment Prompt
          </Link>
          <button type="button" className="btn btn-primary" onClick={() => openCreateModal()}>
            <Plus size={16} /> Create Assessment
          </button>
        </div>
      </header>

      {/* Personal Summary Row */}
      {analytics ? (
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))',
            gap: '0.75rem',
          }}
        >
          <div className="card-surface" style={{ padding: '0.9rem 1rem' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>Uploaded Assessments</div>
            <strong style={{ fontSize: '1.35rem' }} className="tabular-nums">
              {analytics.totalUploadedAssessments}
            </strong>
          </div>
          <div className="card-surface" style={{ padding: '0.9rem 1rem' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>Completed Attempts</div>
            <strong style={{ fontSize: '1.35rem' }} className="tabular-nums">
              {analytics.completedAttempts}
            </strong>
          </div>
          <div className="card-surface" style={{ padding: '0.9rem 1rem' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>Avg Auto Score</div>
            <strong style={{ fontSize: '1.35rem' }} className="tabular-nums">
              {analytics.averageAutoScorePercent !== null ? `${analytics.averageAutoScorePercent}%` : '—'}
            </strong>
          </div>
          <div className="card-surface" style={{ padding: '0.9rem 1rem' }}>
            <div style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>Avg Self-Assessed</div>
            <strong style={{ fontSize: '1.35rem' }} className="tabular-nums">
              {analytics.averageSelfAssessedScorePercent !== null
                ? `${analytics.averageSelfAssessedScorePercent}%`
                : '—'}
            </strong>
          </div>
        </div>
      ) : null}

      {/* 3 Category Cards */}
      <div className="assessment-category-grid">
        {CATEGORIES.map((cat) => {
          const Icon = cat.icon;
          const isSelected = selectedCategoryFilter === cat.id && activeTab === 'library';
          return (
            <button
              key={cat.id}
              type="button"
              className={`assessment-cat-card ${isSelected ? 'active' : ''}`}
              onClick={() => {
                setActiveTab('library');
                setSelectedCategoryFilter((prev) => (prev === cat.id ? '' : cat.id));
              }}
            >
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', width: '100%' }}>
                <div className="assessment-cat-icon">
                  <Icon size={20} />
                </div>
                <span className="badge badge-neutral">
                  {cat.id === 'scenario_based' ? 'Self-Assessed' : 'Auto-Scored'}
                </span>
              </div>
              <h3>{cat.title}</h3>
              <p>{cat.description}</p>
            </button>
          );
        })}
      </div>

      {/* Resume Unfinished Assessment Banner */}
      {resumable.length > 0 && activeTab === 'library' ? (
        <section
          className="card-surface"
          style={{
            padding: '0.95rem 1.15rem',
            display: 'flex',
            flexWrap: 'wrap',
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: '0.75rem',
            borderColor: 'var(--color-lavender)',
          }}
        >
          <div>
            <strong>Unfinished Assessment Ready to Resume</strong>
            <p style={{ fontSize: '0.84rem', color: 'var(--color-text-secondary)', marginTop: '0.15rem' }}>
              {resumable[0].subjectName} — {resumable[0].title}
              {resumable[0].activeAttemptStatus === 'AwaitingSelfEvaluation'
                ? ' (awaiting scenario self-evaluation)'
                : ''}
            </p>
          </div>
          <Link
            to={
              resumable[0].activeAttemptStatus === 'AwaitingSelfEvaluation'
                ? `/assessments/attempts/${resumable[0].activeAttemptId}/result`
                : `/assessments/attempts/${resumable[0].activeAttemptId}`
            }
            className="btn btn-primary btn-sm"
          >
            <Play size={14} />{' '}
            {resumable[0].activeAttemptStatus === 'AwaitingSelfEvaluation'
              ? 'Finish Self-Evaluation'
              : 'Resume Assessment'}
          </Link>
        </section>
      ) : null}

      {/* Tabs: Uploaded Assessments / Assessment History */}
      <div className="tabs-bar" role="tablist" aria-label="Assessments view">
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'library'}
          className={`tab-btn ${activeTab === 'library' ? 'active' : ''}`}
          onClick={() => setActiveTab('library')}
        >
          My Uploaded Assessments
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'history'}
          className={`tab-btn ${activeTab === 'history' ? 'active' : ''}`}
          onClick={() => setActiveTab('history')}
        >
          Assessment History
        </button>
      </div>

      {activeTab === 'library' ? (
        <section style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div className="filter-toolbar">
            <div className="search-control">
              <Search size={15} className="search-control-icon" />
              <input
                type="text"
                className="form-input"
                placeholder="Search uploaded assessments by subject or title..."
                value={search}
                onChange={(e) => setSearch(e.target.value)}
              />
              {search ? (
                <button
                  type="button"
                  className="search-control-clear"
                  aria-label="Clear search"
                  onClick={() => setSearch('')}
                >
                  <X size={13} />
                </button>
              ) : null}
            </div>
            <select
              className="form-input"
              value={selectedCategoryFilter}
              onChange={(e) => setSelectedCategoryFilter(e.target.value as AssessmentCategory | '')}
            >
              <option value="">All Categories</option>
              <option value="mcq">MCQ</option>
              <option value="code_snippets">Code Snippets</option>
              <option value="scenario_based">Scenario-Based</option>
            </select>
          </div>

          {loading ? (
            <LoadingState label="Loading your assessments..." />
          ) : assessments.length === 0 ? (
            <div className="card-surface" style={{ padding: '2rem' }}>
              <EmptyState
                icon={<FileJson size={24} />}
                title="No uploaded assessments yet"
                description="Create your first private assessment by selecting a category, entering a subject name, and uploading an Assessment Schema V1.0 JSON file."
                action={
                  <button type="button" className="btn btn-primary" onClick={() => openCreateModal()}>
                    <Plus size={15} /> Create Assessment
                  </button>
                }
              />
            </div>
          ) : (
            <div className="assessment-list-grid">
              {assessments.map((a) => (
                <article key={a.id} className="assessment-item-card">
                  <div className="assessment-item-meta">
                    <span className="badge badge-lavender">{formatCategoryLabel(a.category)}</span>
                    <span className="badge badge-neutral">{a.difficulty}</span>
                    {a.passingPercentage !== null && a.passingPercentage !== undefined ? (
                      <span className="badge badge-neutral">Pass {a.passingPercentage}%</span>
                    ) : null}
                  </div>
                  <div>
                    <div style={{ fontSize: '0.78rem', fontWeight: 700, color: 'var(--color-lavender)' }}>
                      {a.subjectName}
                    </div>
                    <h3 style={{ fontSize: '1.02rem', fontWeight: 700, marginTop: '0.15rem' }}>{a.title}</h3>
                    {a.description ? (
                      <p style={{ fontSize: '0.82rem', color: 'var(--color-text-secondary)', marginTop: '0.25rem' }}>
                        {a.description}
                      </p>
                    ) : null}
                  </div>

                  <div className="assessment-item-stats">
                    <div>
                      <span>Questions</span>
                      <strong className="tabular-nums">{a.questionCount}</strong>
                    </div>
                    <div>
                      <span>Latest</span>
                      <strong className="tabular-nums">
                        {a.latestScorePercent !== null ? `${a.latestScorePercent}%` : '—'}
                      </strong>
                    </div>
                    <div>
                      <span>Best ({a.attemptCount})</span>
                      <strong className="tabular-nums">
                        {a.bestScorePercent !== null ? `${a.bestScorePercent}%` : '—'}
                      </strong>
                    </div>
                  </div>

                  <div style={{ fontSize: '0.74rem', color: 'var(--color-text-muted)' }}>
                    Uploaded {new Date(a.createdAtUtc).toLocaleDateString()} · {a.totalMarks} marks
                  </div>

                  <div className="assessment-item-actions">
                    {a.activeAttemptId ? (
                      <Link
                        to={
                          a.activeAttemptStatus === 'AwaitingSelfEvaluation'
                            ? `/assessments/attempts/${a.activeAttemptId}/result`
                            : `/assessments/attempts/${a.activeAttemptId}`
                        }
                        className="btn btn-peach btn-sm"
                      >
                        <Play size={13} />{' '}
                        {a.activeAttemptStatus === 'AwaitingSelfEvaluation' ? 'Self-Evaluate' : 'Resume'}
                      </Link>
                    ) : null}
                    <button
                      type="button"
                      className="btn btn-primary btn-sm"
                      disabled={busyId === a.id}
                      onClick={() => void handleStartNew(a.id)}
                    >
                      <Play size={13} /> {a.attemptCount > 0 ? 'New Attempt' : 'Start'}
                    </button>
                    <button
                      type="button"
                      className="btn btn-ghost btn-sm"
                      style={{ marginLeft: 'auto', color: 'var(--color-danger)' }}
                      onClick={() => setRemoveTarget(a)}
                      aria-label={`Remove ${a.title}`}
                      title="Remove from uploaded list (keeps past results)"
                    >
                      <Trash2 size={14} />
                    </button>
                  </div>
                </article>
              ))}
            </div>
          )}
        </section>
      ) : (
        <AssessmentHistoryView onToast={(m) => setToastMsg(m)} />
      )}

      {/* Create Assessment Modal */}
      <Modal
        open={createOpen}
        title="Create Private Assessment"
        onClose={() => {
          if (!uploading) setCreateOpen(false);
        }}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div className="admin-form-field">
            <label htmlFor="assessment-category">1. Assessment Category</label>
            <select
              id="assessment-category"
              className="form-input"
              value={createCategory}
              onChange={(e) => {
                setCreateCategory(e.target.value as AssessmentCategory);
                setPreview(null);
                setValidationErrors([]);
              }}
            >
              <option value="mcq">MCQ (Single / Multiple Choice)</option>
              <option value="code_snippets">Code Snippets (Choice / Typed Output)</option>
              <option value="scenario_based">Scenario-Based (Self-Evaluated)</option>
            </select>
          </div>

          <div className="admin-form-field">
            <label htmlFor="assessment-subject">
              2. Subject / Topic Name <span style={{ color: 'var(--color-danger)' }}>*</span>
            </label>
            <input
              id="assessment-subject"
              type="text"
              className="input-field"
              maxLength={150}
              placeholder="e.g. Entity Framework Core, C# Async/Await, Distributed Systems"
              value={subjectName}
              onChange={(e) => {
                setSubjectName(e.target.value);
                setPreview(null);
              }}
            />
            <span style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>
              Free text — takes precedence over any suggested topic inside the JSON for your personal history.
            </span>
          </div>

          <div className="admin-form-field">
            <label>3. Upload Assessment JSON (Schema V1.0)</label>
            <div className="assessment-upload-zone">
              <input
                ref={fileInputRef}
                type="file"
                accept=".json,application/json"
                style={{ display: 'none' }}
                onChange={(e) => void handleFileSelected(e)}
              />
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => fileInputRef.current?.click()}
              >
                <Upload size={14} /> {fileName ? 'Replace JSON File' : 'Choose JSON File'}
              </button>
              <span style={{ fontSize: '0.8rem', color: 'var(--color-text-secondary)' }}>
                {fileName ? `Selected: ${fileName}` : 'Maximum size 2 MB. Up to 100 questions.'}
              </span>
            </div>
          </div>

          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <button
              type="button"
              className="btn btn-secondary"
              disabled={validating || !rawJson}
              onClick={() => void handleValidate()}
            >
              {validating ? 'Validating...' : 'Validate & Preview'}
            </button>
          </div>

          {uploadError ? (
            <div className="admin-inline-error" role="alert">
              {uploadError}
            </div>
          ) : null}

          {validationErrors.length > 0 ? (
            <div
              className="admin-inline-error"
              role="alert"
              style={{ flexDirection: 'column', alignItems: 'flex-start', gap: '0.4rem' }}
            >
              <strong>Validation Errors ({validationErrors.length}):</strong>
              <ul className="assessment-error-list">
                {validationErrors.slice(0, 15).map((err, i) => (
                  <li key={`${err.path}-${err.code}-${i}`}>
                    <code>{err.path}</code>: {err.message}
                  </li>
                ))}
              </ul>
            </div>
          ) : null}

          {preview?.isValid ? (
            <div
              style={{
                padding: '1rem',
                borderRadius: 'var(--radius-md)',
                background: 'var(--color-success-bg)',
                border: '1px solid rgba(22, 163, 74, 0.35)',
                display: 'flex',
                flexDirection: 'column',
                gap: '0.5rem',
                fontSize: '0.85rem',
              }}
            >
              <strong style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', color: 'var(--color-success)' }}>
                <CheckCircle2 size={16} /> Assessment Validated — Ready to Start
              </strong>
              <div>
                <strong>Subject:</strong> {preview.subjectName} · <strong>Title:</strong> {preview.title}
              </div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.45rem' }}>
                <span className="badge badge-neutral">{formatCategoryLabel(preview.category)}</span>
                <span className="badge badge-neutral">{preview.difficulty}</span>
                <span className="badge badge-neutral">{preview.questionCount} questions</span>
                <span className="badge badge-neutral">{preview.totalMarks} total marks</span>
                {preview.passingPercentage !== null && preview.passingPercentage !== undefined ? (
                  <span className="badge badge-neutral">Pass: {preview.passingPercentage}%</span>
                ) : null}
                {preview.estimatedMinutes ? (
                  <span className="badge badge-neutral">~{preview.estimatedMinutes} min</span>
                ) : null}
              </div>
              <span style={{ fontSize: '0.76rem', color: 'var(--color-text-secondary)' }}>
                Answer keys, reference solutions, and explanations remain hidden until after final submission.
              </span>
            </div>
          ) : null}

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem', paddingTop: '0.25rem' }}>
            <button type="button" className="btn btn-secondary" onClick={() => setCreateOpen(false)} disabled={uploading}>
              Cancel
            </button>
            <button
              type="button"
              className="btn btn-secondary"
              disabled={!preview?.isValid || uploading}
              onClick={() => void handleUploadAndStart(false)}
            >
              Save Only
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={!preview?.isValid || uploading}
              onClick={() => void handleUploadAndStart(true)}
            >
              <Play size={14} /> {uploading ? 'Uploading...' : 'Upload & Start'}
            </button>
          </div>
        </div>
      </Modal>

      {/* Remove Assessment Confirmation Modal */}
      <Modal
        open={removeTarget !== null}
        title="Remove Uploaded Assessment"
        onClose={() => {
          if (!removing) setRemoveTarget(null);
        }}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          <p style={{ fontSize: '0.9rem' }}>
            Remove <strong>{removeTarget?.title}</strong> from your uploaded assessments list?
            Your past attempt results and score history will be preserved.
          </p>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-secondary" onClick={() => setRemoveTarget(null)} disabled={removing}>
              Cancel
            </button>
            <button type="button" className="btn btn-danger" onClick={() => void handleConfirmRemove()} disabled={removing}>
              {removing ? 'Removing...' : 'Remove'}
            </button>
          </div>
        </div>
      </Modal>

      {toastMsg ? <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
