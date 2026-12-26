import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import {
  ArrowLeft,
  CheckCircle2,
  Clock,
  MinusCircle,
  RotateCcw,
  XCircle,
} from 'lucide-react';
import { LoadingState, Toast } from '../../components/SharedUI';
import { fetchAttemptResult, startAssessmentAttempt, submitSelfEvaluation } from './assessmentApi';
import {
  AssessmentCodeBlock,
  AssessmentDiagramBlock,
  formatCategoryLabel,
  formatDuration,
} from './AssessmentContentParts';
import type { AttemptResultResponse, ScenarioSelfEvalRating } from './assessmentTypes';
import './assessments.css';

type ResultFilter = 'all' | 'incorrect' | 'unanswered' | 'partially_correct';

export function AssessmentResultPage() {
  const { attemptId } = useParams<{ attemptId: string }>();
  const navigate = useNavigate();

  const [result, setResult] = useState<AttemptResultResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [filter, setFilter] = useState<ResultFilter>('all');
  const [ratings, setRatings] = useState<Record<string, ScenarioSelfEvalRating>>({});
  const [savingEval, setSavingEval] = useState(false);
  const [retrying, setRetrying] = useState(false);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  useEffect(() => {
    if (!attemptId) return;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    fetchAttemptResult(attemptId, controller.signal)
      .then((data) => {
        if (controller.signal.aborted) return;
        setResult(data);
        const init: Record<string, ScenarioSelfEvalRating> = {};
        for (const qr of data.questionResults) {
          if (qr.selfEvaluationRating) init[qr.questionId] = qr.selfEvaluationRating;
        }
        setRatings(init);
      })
      .catch((err) => {
        if (!controller.signal.aborted) {
          setError(err instanceof Error ? err.message : 'Unable to load results.');
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });

    return () => controller.abort();
  }, [attemptId]);

  if (loading) return <LoadingState label="Loading assessment results..." />;
  if (error || !result) {
    return (
      <div className="assessments-page">
        <div className="admin-inline-error" role="alert">
          {error ?? 'Result not found.'}
        </div>
        <Link to="/assessments" className="btn btn-secondary btn-sm">
          Back to Assessments
        </Link>
      </div>
    );
  }

  const awaitingSelfEval = result.status === 'AwaitingSelfEvaluation';
  const questionMap = new Map(result.questions.map((q) => [q.id, q]));
  const filteredResults = result.questionResults.filter((qr) =>
    filter === 'all' ? true : qr.outcome === filter,
  );

  const pendingScenarioIds = result.questionResults
    .filter((qr) => qr.outcome === 'pending_self_eval' || qr.selfEvaluationRating)
    .map((qr) => qr.questionId);
  const allRated = pendingScenarioIds.every((id) => Boolean(ratings[id]));

  const handleSaveSelfEval = async () => {
    if (!attemptId) return;
    setSavingEval(true);
    try {
      const updated = await submitSelfEvaluation(attemptId, ratings);
      setResult(updated);
      setToastMsg(
        updated.status === 'Completed'
          ? `Self-assessment finalized: ${updated.scorePercent}% (Self-Assessed).`
          : 'Self-evaluation saved. Complete remaining questions to finalize.',
      );
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to save self-evaluation.');
    } finally {
      setSavingEval(false);
    }
  };

  const handleRetake = async () => {
    setRetrying(true);
    try {
      const ws = await startAssessmentAttempt(result.assessmentId);
      navigate(`/assessments/attempts/${ws.attemptId}`);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to start retake.');
    } finally {
      setRetrying(false);
    }
  };

  return (
    <div className="assessments-page">
      <header className="card-surface" style={{ padding: '1.25rem 1.4rem', display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', flexWrap: 'wrap', gap: '0.75rem' }}>
          <div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem', alignItems: 'center', marginBottom: '0.3rem' }}>
              <span className="badge badge-lavender">{formatCategoryLabel(result.category)}</span>
              <span className="badge badge-neutral">{result.difficulty}</span>
              <span className="badge badge-neutral">Attempt {result.attemptNumber}</span>
              <span className={`badge ${result.scoringMethod === 'SelfAssessed' ? 'badge-peach' : 'badge-lavender'}`}>
                {result.scoringMethod === 'SelfAssessed' ? 'Self-Assessed' : 'Automatic Scoring'}
              </span>
              {result.passed !== null ? (
                <span className={`badge ${result.passed ? 'badge-success' : 'badge-danger'}`}>
                  {result.passed ? 'Passed' : 'Did Not Pass'}
                </span>
              ) : null}
            </div>
            <div style={{ fontSize: '0.82rem', fontWeight: 700, color: 'var(--color-lavender)' }}>
              {result.subjectName}
            </div>
            <h1 style={{ fontSize: '1.45rem', fontWeight: 800 }}>{result.assessmentTitle}</h1>
          </div>

          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
            <Link to="/assessments" className="btn btn-secondary btn-sm">
              <ArrowLeft size={14} /> Assessments
            </Link>
            {!result.assessmentIsRemoved ? (
              <button type="button" className="btn btn-primary btn-sm" disabled={retrying} onClick={() => void handleRetake()}>
                <RotateCcw size={14} /> {retrying ? 'Starting...' : 'Retake Assessment'}
              </button>
            ) : null}
          </div>
        </div>

        {/* Metrics Grid */}
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(125px, 1fr))',
            gap: '0.6rem',
            padding: '0.85rem',
            borderRadius: 'var(--radius-md)',
            background: 'var(--color-surface-subtle)',
            border: '1px solid var(--color-divider)',
            fontSize: '0.82rem',
          }}
        >
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Score</span>
            <strong style={{ fontSize: '1.25rem' }} className="tabular-nums">
              {awaitingSelfEval ? 'Pending' : `${result.scorePercent}%`}
            </strong>
          </div>
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Marks</span>
            <strong className="tabular-nums">{result.earnedMarks} / {result.totalMarks}</strong>
          </div>
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Correct</span>
            <strong className="tabular-nums" style={{ color: 'var(--color-success)' }}>{result.correctCount}</strong>
          </div>
          {result.scoringMethod === 'SelfAssessed' ? (
            <div>
              <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Partial</span>
              <strong className="tabular-nums" style={{ color: 'var(--color-warning)' }}>{result.partiallyCorrectCount}</strong>
            </div>
          ) : null}
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Incorrect</span>
            <strong className="tabular-nums" style={{ color: 'var(--color-danger)' }}>{result.incorrectCount}</strong>
          </div>
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Unanswered</span>
            <strong className="tabular-nums">{result.unansweredCount}</strong>
          </div>
          <div>
            <span style={{ color: 'var(--color-text-muted)', display: 'block', fontSize: '0.72rem' }}>Time Taken</span>
            <strong className="tabular-nums" style={{ display: 'inline-flex', alignItems: 'center', gap: '0.25rem' }}>
              <Clock size={12} /> {formatDuration(result.elapsedSeconds)}
            </strong>
          </div>
        </div>

        {result.scoringMethod === 'SelfAssessed' ? (
          <p style={{ fontSize: '0.8rem', color: 'var(--color-text-secondary)' }}>
            <strong>Self-Assessed Result:</strong> Scenario responses are evaluated manually by the learner against the reference solution (Fully correct = 100%, Partially correct = 50%, Incorrect = 0%). This score is not independently verified.
          </p>
        ) : null}
      </header>

      {/* Self-evaluation banner */}
      {awaitingSelfEval ? (
        <div
          className="card-surface"
          style={{
            padding: '1rem 1.2rem',
            borderColor: 'var(--color-peach)',
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'center',
            flexWrap: 'wrap',
            gap: '0.75rem',
          }}
        >
          <div>
            <strong>Manual Self-Evaluation Required</strong>
            <p style={{ fontSize: '0.84rem', color: 'var(--color-text-secondary)', marginTop: '0.15rem' }}>
              Compare your answer against each reference solution below and choose Fully Correct, Partially Correct, or Incorrect.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-primary btn-sm"
            disabled={savingEval || Object.keys(ratings).length === 0}
            onClick={() => void handleSaveSelfEval()}
          >
            {savingEval ? 'Saving...' : allRated ? 'Finalize Self-Assessed Score' : 'Save Self-Evaluation Progress'}
          </button>
        </div>
      ) : null}

      {/* Filters */}
      <div className="tabs-bar" role="tablist" aria-label="Filter results">
        {(
          [
            ['all', `All (${result.questionResults.length})`],
            ['incorrect', `Incorrect (${result.incorrectCount})`],
            ['unanswered', `Unanswered (${result.unansweredCount})`],
            ...(result.scoringMethod === 'SelfAssessed'
              ? [['partially_correct', `Partial (${result.partiallyCorrectCount})`] as [ResultFilter, string]]
              : []),
          ] as [ResultFilter, string][]
        ).map(([id, label]) => (
          <button
            key={id}
            type="button"
            role="tab"
            aria-selected={filter === id}
            className={`tab-btn ${filter === id ? 'active' : ''}`}
            onClick={() => setFilter(id)}
          >
            {label}
          </button>
        ))}
      </div>

      {/* Question Breakdown */}
      <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
        {filteredResults.map((qr, idx) => {
          const q = questionMap.get(qr.questionId);
          if (!q) return null;
          const isScenario = q.type === 'scenario_descriptive';

          return (
            <article key={qr.questionId} className="result-question-card">
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
                <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', flexWrap: 'wrap' }}>
                  <span className="badge badge-neutral">Q{idx + 1}</span>
                  {qr.outcome === 'correct' ? (
                    <span className="badge badge-success"><CheckCircle2 size={12} /> Correct</span>
                  ) : qr.outcome === 'partially_correct' ? (
                    <span className="badge badge-warning"><MinusCircle size={12} /> Partially Correct</span>
                  ) : qr.outcome === 'incorrect' ? (
                    <span className="badge badge-danger"><XCircle size={12} /> Incorrect</span>
                  ) : qr.outcome === 'pending_self_eval' ? (
                    <span className="badge badge-peach">Needs Self-Evaluation</span>
                  ) : (
                    <span className="badge badge-neutral">Unanswered</span>
                  )}
                </div>
                <strong className="tabular-nums" style={{ fontSize: '0.86rem' }}>
                  {qr.earnedMarks} / {qr.availableMarks} marks
                </strong>
              </div>

              <div style={{ fontSize: '0.98rem', fontWeight: 600, whiteSpace: 'pre-wrap' }}>{q.question}</div>

              {q.codeSnippets?.map((snip, i) => (
                <AssessmentCodeBlock key={i} snippet={snip} />
              ))}
              {q.diagram ? <AssessmentDiagramBlock diagram={q.diagram} /> : null}

              {/* Submitted Answer */}
              <div className="result-reference-box">
                <strong style={{ fontSize: '0.78rem', color: 'var(--color-text-secondary)' }}>Your Answer</strong>
                {q.options ? (
                  <p>
                    {qr.learnerAnswer?.selectedOptionIds?.length
                      ? qr.learnerAnswer.selectedOptionIds
                          .map((oid) => q.options?.find((o) => o.id === oid)?.text ?? oid)
                          .join(' | ')
                      : '(Unanswered)'}
                  </p>
                ) : q.type === 'typed_output' ? (
                  <pre style={{ margin: 0, fontFamily: 'var(--font-mono)', whiteSpace: 'pre-wrap' }}>
                    {qr.learnerAnswer?.typedAnswer || '(Unanswered)'}
                  </pre>
                ) : (
                  <p style={{ whiteSpace: 'pre-wrap' }}>
                    {qr.learnerAnswer?.scenarioAnswer || '(Unanswered)'}
                  </p>
                )}
              </div>

              {/* Correct / Reference Answer */}
              {qr.correctOptionIds?.length && q.options ? (
                <div className="result-reference-box" style={{ borderColor: 'rgba(22, 163, 74, 0.35)' }}>
                  <strong style={{ fontSize: '0.78rem', color: 'var(--color-success)' }}>Correct Answer</strong>
                  <p>
                    {qr.correctOptionIds
                      .map((oid) => q.options?.find((o) => o.id === oid)?.text ?? oid)
                      .join(' | ')}
                  </p>
                </div>
              ) : null}

              {qr.acceptableAnswers?.length ? (
                <div className="result-reference-box" style={{ borderColor: 'rgba(22, 163, 74, 0.35)' }}>
                  <strong style={{ fontSize: '0.78rem', color: 'var(--color-success)' }}>Acceptable Output(s)</strong>
                  <pre style={{ margin: 0, fontFamily: 'var(--font-mono)', whiteSpace: 'pre-wrap' }}>
                    {qr.acceptableAnswers.join('\n---\n')}
                  </pre>
                </div>
              ) : null}

              {qr.referenceSolution ? (
                <div className="result-reference-box" style={{ borderColor: 'rgba(22, 163, 74, 0.35)' }}>
                  <strong style={{ fontSize: '0.78rem', color: 'var(--color-success)' }}>Reference Solution</strong>
                  <p style={{ whiteSpace: 'pre-wrap' }}>{qr.referenceSolution}</p>
                </div>
              ) : null}

              {qr.evaluationCriteria?.length ? (
                <div className="result-reference-box">
                  <strong style={{ fontSize: '0.78rem' }}>Evaluation Criteria</strong>
                  <ul style={{ margin: 0, paddingLeft: '1.15rem' }}>
                    {qr.evaluationCriteria.map((c, i) => <li key={i}>{c}</li>)}
                  </ul>
                </div>
              ) : null}

              {qr.expectedDecisions?.length ? (
                <div className="result-reference-box">
                  <strong style={{ fontSize: '0.78rem' }}>Expected Engineering Decisions</strong>
                  <ul style={{ margin: 0, paddingLeft: '1.15rem' }}>
                    {qr.expectedDecisions.map((c, i) => <li key={i}>{c}</li>)}
                  </ul>
                </div>
              ) : null}

              {qr.tradeOffs?.length ? (
                <div className="result-reference-box">
                  <strong style={{ fontSize: '0.78rem' }}>Key Trade-offs</strong>
                  <ul style={{ margin: 0, paddingLeft: '1.15rem' }}>
                    {qr.tradeOffs.map((c, i) => <li key={i}>{c}</li>)}
                  </ul>
                </div>
              ) : null}

              {qr.alternativeApproaches?.length ? (
                <div className="result-reference-box">
                  <strong style={{ fontSize: '0.78rem' }}>Alternative Approaches</strong>
                  <ul style={{ margin: 0, paddingLeft: '1.15rem' }}>
                    {qr.alternativeApproaches.map((c, i) => <li key={i}>{c}</li>)}
                  </ul>
                </div>
              ) : null}

              {qr.commonMistakes?.length ? (
                <div className="result-reference-box">
                  <strong style={{ fontSize: '0.78rem' }}>Common Mistakes</strong>
                  <ul style={{ margin: 0, paddingLeft: '1.15rem' }}>
                    {qr.commonMistakes.map((c, i) => <li key={i}>{c}</li>)}
                  </ul>
                </div>
              ) : null}

              <div style={{ fontSize: '0.86rem', color: 'var(--color-text-secondary)' }}>
                <strong style={{ color: 'var(--color-text)' }}>Explanation:</strong>{' '}
                <span style={{ whiteSpace: 'pre-wrap' }}>{qr.explanation}</span>
              </div>

              {/* Manual self-evaluation controls for answered scenario questions */}
              {isScenario && awaitingSelfEval && qr.outcome !== 'unanswered' ? (
                <div
                  style={{
                    display: 'flex',
                    flexWrap: 'wrap',
                    gap: '0.5rem',
                    paddingTop: '0.65rem',
                    borderTop: '1px solid var(--color-divider)',
                    alignItems: 'center',
                  }}
                >
                  <span style={{ fontSize: '0.82rem', fontWeight: 600 }}>Rate your answer:</span>
                  {(
                    [
                      ['fully_correct', 'Fully Correct (100%)', 'btn-primary'],
                      ['partially_correct', 'Partially Correct (50%)', 'btn-peach'],
                      ['incorrect', 'Incorrect (0%)', 'btn-danger'],
                    ] as [ScenarioSelfEvalRating, string, string][]
                  ).map(([val, label, activeCls]) => {
                    const selected = ratings[qr.questionId] === val;
                    return (
                      <button
                        key={val}
                        type="button"
                        className={`btn btn-sm ${selected ? activeCls : 'btn-secondary'}`}
                        onClick={() => setRatings((prev) => ({ ...prev, [qr.questionId]: val }))}
                      >
                        {label}
                      </button>
                    );
                  })}
                </div>
              ) : null}
            </article>
          );
        })}
      </div>

      {toastMsg ? <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
