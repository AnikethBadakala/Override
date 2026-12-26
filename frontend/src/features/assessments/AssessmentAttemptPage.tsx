import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import {
  AlertTriangle,
  ArrowLeft,
  ArrowRight,
  CheckCircle2,
  Clock,
  Flag,
  Save,
  Send,
} from 'lucide-react';
import { LoadingState, Modal, Toast } from '../../components/SharedUI';
import { fetchAttemptWorkspace, saveAttemptProgress, submitAttempt } from './assessmentApi';
import {
  AssessmentCodeBlock,
  AssessmentDiagramBlock,
  AssessmentTableBlock,
  formatCategoryLabel,
  formatDuration,
} from './AssessmentContentParts';
import type { AttemptWorkspaceResponse, LearnerAnswer, SanitizedQuestion } from './assessmentTypes';
import './assessments.css';

function isAnswered(q: SanitizedQuestion, ans?: LearnerAnswer): boolean {
  if (!ans) return false;
  if (q.type === 'single_choice' || q.type === 'multiple_choice') {
    return Array.isArray(ans.selectedOptionIds) && ans.selectedOptionIds.length > 0;
  }
  if (q.type === 'typed_output') {
    return Boolean(ans.typedAnswer && ans.typedAnswer.trim().length > 0);
  }
  return Boolean(ans.scenarioAnswer && ans.scenarioAnswer.trim().length > 0);
}

export function AssessmentAttemptPage() {
  const { attemptId } = useParams<{ attemptId: string }>();
  const navigate = useNavigate();

  const [workspace, setWorkspace] = useState<AttemptWorkspaceResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  const [currentIndex, setCurrentIndex] = useState(0);
  const [answers, setAnswers] = useState<Record<string, LearnerAnswer>>({});
  const [flaggedIds, setFlaggedIds] = useState<string[]>([]);
  const [elapsedSeconds, setElapsedSeconds] = useState(0);
  const [concurrencyVersion, setConcurrencyVersion] = useState(1);
  const [saving, setSaving] = useState(false);
  const [lastSavedAt, setLastSavedAt] = useState<string | null>(null);
  const [reviewOpen, setReviewOpen] = useState(false);
  const [confirmSubmitOpen, setConfirmSubmitOpen] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const dirtyRef = useRef(false);

  useEffect(() => {
    if (!attemptId) return;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    fetchAttemptWorkspace(attemptId, controller.signal)
      .then((ws) => {
        if (controller.signal.aborted) return;
        if (ws.status !== 'InProgress') {
          navigate(`/assessments/attempts/${ws.attemptId}/result`, { replace: true });
          return;
        }
        setWorkspace(ws);
        setCurrentIndex(ws.currentQuestionIndex);
        setAnswers(ws.answers ?? {});
        setFlaggedIds(ws.flaggedQuestionIds ?? []);
        setElapsedSeconds(ws.elapsedSeconds);
        setConcurrencyVersion(ws.concurrencyVersion);
        setLastSavedAt(ws.lastSavedAtUtc);
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to load assessment attempt.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [attemptId, navigate]);

  // Active elapsed timer (pauses when tab is hidden)
  useEffect(() => {
    if (!workspace || workspace.status !== 'InProgress') return;
    const id = window.setInterval(() => {
      if (document.visibilityState === 'visible') {
        setElapsedSeconds((prev) => prev + 1);
      }
    }, 1000);
    return () => window.clearInterval(id);
  }, [workspace]);

  const persistProgress = useCallback(
    async (silent = true) => {
      if (!attemptId || !workspace || workspace.status !== 'InProgress' || saving) return;
      setSaving(true);
      try {
        const res = await saveAttemptProgress(attemptId, {
          currentQuestionIndex: currentIndex,
          elapsedSeconds,
          expectedConcurrencyVersion: concurrencyVersion,
          answers,
          flaggedQuestionIds: flaggedIds,
        });
        setConcurrencyVersion(res.concurrencyVersion);
        setLastSavedAt(res.lastSavedAtUtc);
        dirtyRef.current = false;
        if (!silent) setToastMsg('Progress saved. You can safely resume later.');
      } catch (err) {
        if (!silent) {
          setToastMsg(err instanceof Error ? err.message : 'Unable to save progress.');
        }
      } finally {
        setSaving(false);
      }
    },
    [attemptId, workspace, saving, currentIndex, elapsedSeconds, concurrencyVersion, answers, flaggedIds],
  );

  // Auto-save every 15 seconds when dirty
  useEffect(() => {
    if (!workspace || workspace.status !== 'InProgress') return;
    const id = window.setInterval(() => {
      if (dirtyRef.current) {
        void persistProgress(true);
      }
    }, 15000);
    return () => window.clearInterval(id);
  }, [workspace, persistProgress]);

  if (loading) return <LoadingState label="Loading assessment workspace..." />;
  if (error || !workspace) {
    return (
      <div className="assessments-page">
        <div className="admin-inline-error" role="alert">
          {error ?? 'Attempt not found.'}
        </div>
        <div>
          <Link to="/assessments" className="btn btn-secondary btn-sm">
            Back to Assessments
          </Link>
        </div>
      </div>
    );
  }

  const questions = workspace.questions;
  const currentQuestion = questions[currentIndex];
  const currentAnswer = currentQuestion ? answers[currentQuestion.id] : undefined;
  const isFlagged = currentQuestion ? flaggedIds.includes(currentQuestion.id) : false;
  const answeredCount = questions.filter((q) => isAnswered(q, answers[q.id])).length;
  const unansweredCount = questions.length - answeredCount;
  const progressPct = questions.length > 0 ? Math.round((answeredCount / questions.length) * 100) : 0;

  const updateAnswer = (qId: string, next: LearnerAnswer) => {
    dirtyRef.current = true;
    setAnswers((prev) => ({ ...prev, [qId]: next }));
  };

  const toggleOption = (q: SanitizedQuestion, optionId: string) => {
    const existing = answers[q.id]?.selectedOptionIds ?? [];
    if (q.type === 'single_choice') {
      updateAnswer(q.id, { selectedOptionIds: [optionId] });
    } else {
      const next = existing.includes(optionId)
        ? existing.filter((id) => id !== optionId)
        : [...existing, optionId];
      updateAnswer(q.id, { selectedOptionIds: next });
    }
  };

  const toggleFlag = (qId: string) => {
    dirtyRef.current = true;
    setFlaggedIds((prev) => (prev.includes(qId) ? prev.filter((id) => id !== qId) : [...prev, qId]));
  };

  const handleSubmit = async () => {
    if (!attemptId) return;
    setSubmitting(true);
    try {
      const result = await submitAttempt(attemptId, {
        elapsedSeconds,
        expectedConcurrencyVersion: concurrencyVersion,
        answers,
        flaggedQuestionIds: flaggedIds,
      });
      navigate(`/assessments/attempts/${result.attemptId}/result`, { replace: true });
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to submit assessment.');
      setConfirmSubmitOpen(false);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="assessments-page">
      {/* Header */}
      <header className="card-surface" style={{ padding: '1rem 1.25rem', display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'flex-start', gap: '0.75rem' }}>
          <div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem', alignItems: 'center', marginBottom: '0.25rem' }}>
              <span className="badge badge-lavender">{formatCategoryLabel(workspace.category)}</span>
              <span className="badge badge-neutral">{workspace.difficulty}</span>
              <span className="badge badge-neutral">Attempt {workspace.attemptNumber}</span>
              <span style={{ fontSize: '0.8rem', fontWeight: 700, color: 'var(--color-lavender)' }}>
                {workspace.subjectName}
              </span>
            </div>
            <h1 style={{ fontSize: '1.35rem', fontWeight: 800 }}>{workspace.assessmentTitle}</h1>
          </div>

          <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '0.5rem' }}>
            <span className="badge badge-neutral tabular-nums" title="Active elapsed time">
              <Clock size={13} /> {formatDuration(elapsedSeconds)}
            </span>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              disabled={saving}
              onClick={() => void persistProgress(false)}
            >
              <Save size={14} /> {saving ? 'Saving...' : 'Save Progress'}
            </button>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => setReviewOpen(true)}
            >
              Review Assessment
            </button>
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={() => setConfirmSubmitOpen(true)}
            >
              <Send size={14} /> Submit
            </button>
          </div>
        </div>

        <div style={{ display: 'flex', alignItems: 'center', gap: '0.75rem', fontSize: '0.8rem', color: 'var(--color-text-secondary)' }}>
          <span className="tabular-nums">
            Answered <strong>{answeredCount}</strong> / {questions.length} ({progressPct}%)
          </span>
          <div style={{ flex: 1, height: 6, borderRadius: 999, background: 'var(--color-surface-subtle)', overflow: 'hidden' }}>
            <div style={{ width: `${progressPct}%`, height: '100%', background: 'var(--color-lavender)', transition: 'width 0.2s' }} />
          </div>
          {lastSavedAt ? (
            <span style={{ fontSize: '0.74rem', color: 'var(--color-text-muted)' }}>
              Saved {new Date(lastSavedAt).toLocaleTimeString()}
            </span>
          ) : null}
        </div>
      </header>

      {workspace.instructions ? (
        <div style={{ fontSize: '0.84rem', color: 'var(--color-text-secondary)', padding: '0 0.2rem' }}>
          <strong>Instructions:</strong> {workspace.instructions}
        </div>
      ) : null}

      <div className="attempt-layout">
        {/* Question Area */}
        {currentQuestion ? (
          <section className="attempt-question-card">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', flexWrap: 'wrap' }}>
                <span className="badge badge-lavender">
                  Question {currentIndex + 1} of {questions.length}
                </span>
                <span className="badge badge-neutral">
                  {currentQuestion.type === 'multiple_choice'
                    ? 'Multiple Choice (select all that apply)'
                    : currentQuestion.type === 'single_choice'
                      ? 'Single Choice'
                      : currentQuestion.type === 'typed_output'
                        ? 'Typed Output'
                        : 'Scenario-Based (Self-Evaluated)'}
                </span>
                <span className="badge badge-neutral tabular-nums">
                  {currentQuestion.marks} mark{currentQuestion.marks === 1 ? '' : 's'}
                </span>
              </div>

              <button
                type="button"
                className={`btn btn-sm ${isFlagged ? 'btn-peach' : 'btn-secondary'}`}
                onClick={() => toggleFlag(currentQuestion.id)}
              >
                <Flag size={13} /> {isFlagged ? 'Flagged' : 'Mark for Review'}
              </button>
            </div>

            <div style={{ fontSize: '1.05rem', fontWeight: 600, lineHeight: 1.55, whiteSpace: 'pre-wrap' }}>
              {currentQuestion.question}
            </div>

            {currentQuestion.context ? (
              <div
                style={{
                  padding: '0.85rem 1rem',
                  borderRadius: 'var(--radius-md)',
                  background: 'var(--color-surface-subtle)',
                  border: '1px solid var(--color-divider)',
                  fontSize: '0.88rem',
                  whiteSpace: 'pre-wrap',
                }}
              >
                {currentQuestion.context}
              </div>
            ) : null}

            {currentQuestion.requirements && currentQuestion.requirements.length > 0 ? (
              <div>
                <strong style={{ fontSize: '0.82rem' }}>Requirements</strong>
                <ul style={{ margin: '0.3rem 0 0', paddingLeft: '1.2rem', fontSize: '0.86rem' }}>
                  {currentQuestion.requirements.map((r, i) => (
                    <li key={i}>{r}</li>
                  ))}
                </ul>
              </div>
            ) : null}

            {currentQuestion.constraints && currentQuestion.constraints.length > 0 ? (
              <div>
                <strong style={{ fontSize: '0.82rem' }}>Constraints</strong>
                <ul style={{ margin: '0.3rem 0 0', paddingLeft: '1.2rem', fontSize: '0.86rem' }}>
                  {currentQuestion.constraints.map((c, i) => (
                    <li key={i}>{c}</li>
                  ))}
                </ul>
              </div>
            ) : null}

            {currentQuestion.codeSnippets?.map((snip, i) => (
              <AssessmentCodeBlock key={i} snippet={snip} />
            ))}

            {currentQuestion.diagram ? (
              <AssessmentDiagramBlock diagram={currentQuestion.diagram} />
            ) : null}

            {currentQuestion.tables?.map((tbl, i) => (
              <AssessmentTableBlock key={i} table={tbl} />
            ))}

            {/* Answer Controls */}
            {(currentQuestion.type === 'single_choice' || currentQuestion.type === 'multiple_choice') &&
            currentQuestion.options ? (
              <div style={{ display: 'flex', flexDirection: 'column', gap: '0.55rem' }}>
                {currentQuestion.options.map((opt) => {
                  const selected = currentAnswer?.selectedOptionIds?.includes(opt.id) ?? false;
                  return (
                    <label
                      key={opt.id}
                      className={`attempt-option ${selected ? 'selected' : ''}`}
                    >
                      <input
                        type={currentQuestion.type === 'single_choice' ? 'radio' : 'checkbox'}
                        name={`q-${currentQuestion.id}`}
                        checked={selected}
                        onChange={() => toggleOption(currentQuestion, opt.id)}
                      />
                      <div style={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column', gap: '0.45rem' }}>
                        <span style={{ fontSize: '0.92rem' }}>{opt.text}</span>
                        {opt.codeSnippet ? <AssessmentCodeBlock snippet={opt.codeSnippet} /> : null}
                      </div>
                    </label>
                  );
                })}
                {currentAnswer?.selectedOptionIds?.length ? (
                  <div>
                    <button
                      type="button"
                      className="btn btn-ghost btn-sm"
                      onClick={() => updateAnswer(currentQuestion.id, { selectedOptionIds: [] })}
                    >
                      Clear selection
                    </button>
                  </div>
                ) : null}
              </div>
            ) : null}

            {currentQuestion.type === 'typed_output' ? (
              <div className="admin-form-field">
                <label htmlFor={`typed-${currentQuestion.id}`}>
                  Your Output Answer{' '}
                  <span style={{ fontSize: '0.76rem', color: 'var(--color-text-muted)' }}>
                    ({currentQuestion.caseSensitive ? 'Case-sensitive' : 'Case-insensitive'} exact match against predefined output)
                  </span>
                </label>
                <textarea
                  id={`typed-${currentQuestion.id}`}
                  className="input-field"
                  style={{ fontFamily: 'var(--font-mono)' }}
                  rows={4}
                  placeholder={currentQuestion.answerPlaceholder ?? 'Enter the exact expected output...'}
                  value={currentAnswer?.typedAnswer ?? ''}
                  onChange={(e) => updateAnswer(currentQuestion.id, { typedAnswer: e.target.value })}
                />
              </div>
            ) : null}

            {currentQuestion.type === 'scenario_descriptive' ? (
              <div className="admin-form-field">
                <label htmlFor={`scenario-${currentQuestion.id}`}>
                  Your Proposed Solution & Trade-offs
                </label>
                <textarea
                  id={`scenario-${currentQuestion.id}`}
                  className="input-field"
                  rows={8}
                  placeholder={
                    currentQuestion.answerPlaceholder ??
                    'Outline your diagnosis, architecture decisions, trade-offs, and mitigation plan...'
                  }
                  value={currentAnswer?.scenarioAnswer ?? ''}
                  onChange={(e) => updateAnswer(currentQuestion.id, { scenarioAnswer: e.target.value })}
                />
                <span style={{ fontSize: '0.75rem', color: 'var(--color-text-muted)' }}>
                  Reference solutions and evaluation criteria will be revealed after submission for manual self-evaluation.
                </span>
              </div>
            ) : null}

            {/* Prev / Next Footer */}
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', paddingTop: '0.5rem', borderTop: '1px solid var(--color-divider)', flexWrap: 'wrap', gap: '0.5rem' }}>
              <button
                type="button"
                className="btn btn-secondary"
                disabled={currentIndex === 0}
                onClick={() => setCurrentIndex((i) => Math.max(0, i - 1))}
              >
                <ArrowLeft size={15} /> Previous
              </button>

              {currentIndex < questions.length - 1 ? (
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => setCurrentIndex((i) => Math.min(questions.length - 1, i + 1))}
                >
                  Next <ArrowRight size={15} />
                </button>
              ) : (
                <button
                  type="button"
                  className="btn btn-primary"
                  onClick={() => setReviewOpen(true)}
                >
                  Review & Submit <ArrowRight size={15} />
                </button>
              )}
            </div>
          </section>
        ) : null}

        {/* Question Navigator Sidebar */}
        <aside className="attempt-navigator" aria-label="Question navigator">
          <strong style={{ fontSize: '0.88rem' }}>Question Navigator</strong>
          <div className="attempt-nav-grid">
            {questions.map((q, idx) => {
              const ans = isAnswered(q, answers[q.id]);
              const flg = flaggedIds.includes(q.id);
              const cur = idx === currentIndex;
              return (
                <button
                  key={q.id}
                  type="button"
                  className={`attempt-nav-btn ${cur ? 'current' : ''} ${!cur && ans ? 'answered' : ''} ${flg ? 'flagged' : ''}`}
                  onClick={() => setCurrentIndex(idx)}
                  aria-label={`Go to question ${idx + 1}${ans ? ', answered' : ''}${flg ? ', flagged' : ''}`}
                >
                  {idx + 1}
                </button>
              );
            })}
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.3rem', fontSize: '0.76rem', color: 'var(--color-text-secondary)' }}>
            <div>Answered: <strong>{answeredCount}</strong></div>
            <div>Unanswered: <strong>{unansweredCount}</strong></div>
            <div>Flagged for review: <strong>{flaggedIds.length}</strong></div>
          </div>

          <Link to="/assessments" className="btn btn-ghost btn-sm" onClick={() => void persistProgress(true)}>
            Save & Exit to List
          </Link>
        </aside>
      </div>

      {/* Review Screen Modal */}
      <Modal
        open={reviewOpen}
        title="Review Assessment Before Submission"
        onClose={() => setReviewOpen(false)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          <div style={{ display: 'flex', gap: '0.6rem', flexWrap: 'wrap' }}>
            <span className="badge badge-neutral">Total: {questions.length}</span>
            <span className="badge badge-success">Answered: {answeredCount}</span>
            <span className={`badge ${unansweredCount > 0 ? 'badge-warning' : 'badge-neutral'}`}>
              Unanswered: {unansweredCount}
            </span>
            <span className="badge badge-peach">Flagged: {flaggedIds.length}</span>
          </div>

          {unansweredCount > 0 ? (
            <div style={{ display: 'flex', gap: '0.5rem', padding: '0.7rem 0.85rem', borderRadius: 'var(--radius-md)', background: 'var(--color-warning-bg)', color: 'var(--color-warning)', fontSize: '0.84rem' }}>
              <AlertTriangle size={18} style={{ flexShrink: 0 }} />
              <span>You have {unansweredCount} unanswered question(s). Unanswered questions receive 0 marks.</span>
            </div>
          ) : null}

          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.45rem', maxHeight: '45vh', overflowY: 'auto' }}>
            {questions.map((q, idx) => {
              const ans = isAnswered(q, answers[q.id]);
              const flg = flaggedIds.includes(q.id);
              return (
                <button
                  key={q.id}
                  type="button"
                  onClick={() => {
                    setCurrentIndex(idx);
                    setReviewOpen(false);
                  }}
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    gap: '0.6rem',
                    padding: '0.65rem 0.8rem',
                    borderRadius: 'var(--radius-md)',
                    border: '1px solid var(--color-divider)',
                    background: 'var(--color-surface-subtle)',
                    textAlign: 'left',
                  }}
                >
                  <span style={{ fontSize: '0.84rem', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    <strong>Q{idx + 1}.</strong> {q.question}
                  </span>
                  <span style={{ display: 'flex', gap: '0.3rem', flexShrink: 0 }}>
                    {flg ? <span className="badge badge-peach">Flagged</span> : null}
                    <span className={`badge ${ans ? 'badge-success' : 'badge-neutral'}`}>
                      {ans ? <CheckCircle2 size={11} /> : null} {ans ? 'Answered' : 'Skipped'}
                    </span>
                  </span>
                </button>
              );
            })}
          </div>

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-secondary" onClick={() => setReviewOpen(false)}>
              Continue Editing
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setReviewOpen(false);
                setConfirmSubmitOpen(true);
              }}
            >
              <Send size={14} /> Final Submit
            </button>
          </div>
        </div>
      </Modal>

      {/* Final Submit Confirmation Modal */}
      <Modal
        open={confirmSubmitOpen}
        title="Confirm Final Submission"
        onClose={() => {
          if (!submitting) setConfirmSubmitOpen(false);
        }}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          <p style={{ fontSize: '0.9rem' }}>
            Once submitted, your answers for <strong>Attempt {workspace.attemptNumber}</strong> will be locked.
            {unansweredCount > 0 ? ` (${unansweredCount} question(s) are currently unanswered.)` : ''}
          </p>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
            <button type="button" className="btn btn-secondary" onClick={() => setConfirmSubmitOpen(false)} disabled={submitting}>
              Cancel
            </button>
            <button type="button" className="btn btn-primary" onClick={() => void handleSubmit()} disabled={submitting}>
              <Send size={14} /> {submitting ? 'Submitting...' : 'Submit Assessment'}
            </button>
          </div>
        </div>
      </Modal>

      {toastMsg ? <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
