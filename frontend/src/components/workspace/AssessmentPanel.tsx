import { useEffect, useState } from 'react';
import { CheckCircle2, Lock, RotateCcw, Sparkles, XCircle } from 'lucide-react';
import { submitAssessment } from '../../lib/api';
import type {
  AssessmentSubmitResult,
  DifficultyLevel,
  LessonAssessment,
} from '../../types';

interface AssessmentPanelProps {
  assessment: LessonAssessment;
  levelLabel: string;
  topicId?: string;
  difficultyLevel?: DifficultyLevel;
  lessonRevision?: number;
  gradingAvailable?: boolean;
  isAdminPreview?: boolean;
  alreadyPassed?: boolean;
  onResult?: (result: AssessmentSubmitResult) => void;
  onPass?: () => void;
}

export function AssessmentPanel({
  assessment,
  levelLabel,
  topicId,
  difficultyLevel,
  lessonRevision,
  gradingAvailable = false,
  isAdminPreview = false,
  alreadyPassed = false,
  onResult,
  onPass,
}: AssessmentPanelProps) {
  const [answers, setAnswers] = useState<Record<string, number>>({});
  const [submitted, setSubmitted] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [serverResult, setServerResult] = useState<AssessmentSubmitResult | null>(null);

  // Reset attempt state when switching difficulty level or topic.
  useEffect(() => {
    setAnswers({});
    setSubmitted(false);
    setSubmitting(false);
    setError(null);
    setServerResult(null);
  }, [topicId, difficultyLevel, lessonRevision]);

  const canUseServerGrading =
    !isAdminPreview && gradingAvailable && Boolean(topicId) && difficultyLevel !== undefined && Boolean(lessonRevision);
  const canGradeLocally = isAdminPreview;
  const total = assessment.questions.length;
  const answeredCount = Object.keys(answers).length;

  const localCorrectCount = canGradeLocally
    ? assessment.questions.reduce(
        (sum, q) => sum + (q.correctIndex !== undefined && answers[q.id] === q.correctIndex ? 1 : 0),
        0,
      )
    : 0;
  const localScorePercent = total > 0 ? Math.round((localCorrectCount / total) * 100) : 0;
  const localPassed = total > 0 && localCorrectCount / total >= assessment.passPercent / 100;

  const displayCorrectCount = serverResult ? serverResult.correctCount : localCorrectCount;
  const displayScorePercent = serverResult ? serverResult.scorePercent : localScorePercent;
  const displayPassed = serverResult ? serverResult.passed : localPassed;

  const feedbackByQuestion = serverResult
    ? new Map(serverResult.feedback.map((f) => [f.questionId, f]))
    : null;

  const handleSubmit = async () => {
    setError(null);
    if (canGradeLocally) {
      setSubmitted(true);
      if (localPassed && onPass) onPass();
      return;
    }

    if (!canUseServerGrading || !topicId || difficultyLevel === undefined || !lessonRevision) {
      return;
    }

    setSubmitting(true);
    try {
      const result = await submitAssessment(topicId, difficultyLevel, lessonRevision, answers);
      setServerResult(result);
      setSubmitted(true);
      onResult?.(result);
      if (result.passed && onPass) onPass();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Unable to submit assessment.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleRetry = () => {
    setAnswers({});
    setSubmitted(false);
    setError(null);
    setServerResult(null);
  };

  return (
    <div className="assessment-panel">
      <div className="assessment-header">
        <div>
          <span className={`badge ${isAdminPreview ? 'badge-peach' : alreadyPassed || displayPassed ? 'badge-success' : 'badge-lavender'}`}>
            {isAdminPreview
              ? 'Admin Preview (Answer Key Visible)'
              : alreadyPassed && !submitted
                ? 'Passed Previously'
                : 'Server-Graded Assessment'}
          </span>
          <h2>{levelLabel} Assessment</h2>
          <p className="assessment-sub">
            Pass threshold: <strong>{assessment.passPercent}%</strong> ({total} questions).
            {isAdminPreview
              ? ' Answer keys and explanations are shown only in Admin Preview.'
              : ' Graded securely on the server. Answer keys and explanations appear after submission.'}
          </p>
        </div>

        {(canGradeLocally || serverResult) && submitted ? (
          <div className={`score-pill ${displayPassed ? 'passed' : 'failed'}`}>
            {displayPassed ? <CheckCircle2 size={18} /> : <XCircle size={18} />}
            <span>
              {displayCorrectCount}/{total} ({displayScorePercent}%) · {displayPassed ? 'Passed' : 'Retry needed'}
            </span>
          </div>
        ) : null}
      </div>

      {serverResult ? (
        <div className="catalog-banner" role="status">
          <Sparkles size={15} aria-hidden="true" />
          <span>
            {serverResult.passed ? (
              <>
                <strong>Congratulations!</strong> You passed with {serverResult.scorePercent}%.
                {serverResult.xpAwarded > 0 ? ` Earned +${serverResult.xpAwarded} XP.` : ''}
                {serverResult.topicMasteredNow ? ' Topic mastered across all available levels!' : ''}
                {serverResult.nextRevisionDueAtUtc
                  ? ` Next revision scheduled for ${new Date(serverResult.nextRevisionDueAtUtc).toLocaleDateString()}.`
                  : ''}
              </>
            ) : (
              <>
                <strong>Score: {serverResult.scorePercent}%</strong> (need {serverResult.passPercent}% to pass).
                Review the explanations below and retry whenever you are ready.
              </>
            )}
          </span>
        </div>
      ) : null}

      {error ? (
        <div className="admin-inline-error" role="alert">
          {error}
        </div>
      ) : null}

      {!canGradeLocally && !canUseServerGrading ? (
        <div className="catalog-banner" role="status">
          <Lock size={15} aria-hidden="true" />
          <span>
            <strong>Submission unavailable:</strong> Grading requires an active published lesson.
          </span>
        </div>
      ) : null}

      <div className="assessment-questions">
        {assessment.questions.map((q, qIdx) => {
          const picked = answers[q.id];
          const serverFb = feedbackByQuestion?.get(q.id);
          const correctIndex = serverFb ? serverFb.correctIndex : q.correctIndex;
          const explanation = serverFb ? serverFb.explanation : q.explanation;
          const qCorrect = serverFb
            ? serverFb.isCorrect
            : canGradeLocally && q.correctIndex !== undefined && picked === q.correctIndex;

          const showFeedback = (canGradeLocally && (submitted || isAdminPreview)) || Boolean(serverFb);

          return (
            <fieldset key={q.id} className="assessment-q">
              <legend>
                <span className="q-num">Q{qIdx + 1}</span>
                {q.question}
              </legend>

              <div className="mcq-options">
                {q.options.map((opt, optIdx) => {
                  const isSelected = picked === optIdx;
                  let stateClass = '';
                  if (showFeedback) {
                    if (optIdx === correctIndex) stateClass = 'correct';
                    else if (submitted && isSelected) stateClass = 'incorrect';
                  } else if (isSelected) {
                    stateClass = 'selected';
                  }

                  return (
                    <label key={`${q.id}-${optIdx}`} className={`mcq-option ${stateClass}`}>
                      <input
                        type="radio"
                        name={`${levelLabel}-${q.id}`}
                        value={optIdx}
                        checked={isSelected}
                        disabled={submitted || submitting}
                        onChange={() =>
                          setAnswers((prev) => ({
                            ...prev,
                            [q.id]: optIdx,
                          }))
                        }
                      />
                      <span>{opt}</span>
                    </label>
                  );
                })}
              </div>

              {showFeedback && explanation ? (
                <p className={`mcq-feedback ${submitted ? (qCorrect ? 'ok' : 'err') : 'ok'}`}>
                  {submitted ? <strong>{qCorrect ? 'Correct. ' : 'Incorrect. '}</strong> : <strong>Answer Key: </strong>}
                  {explanation}
                </p>
              ) : null}
            </fieldset>
          );
        })}
      </div>

      <div className="assessment-actions">
        {canGradeLocally || canUseServerGrading ? (
          !submitted ? (
            <button
              type="button"
              className="btn btn-primary"
              disabled={answeredCount < total || submitting}
              onClick={() => void handleSubmit()}
            >
              {submitting
                ? 'Grading on server...'
                : canGradeLocally
                  ? `Test Grading (${answeredCount}/${total})`
                  : `Submit Assessment (${answeredCount}/${total})`}
            </button>
          ) : (
            <button type="button" className="btn btn-secondary" onClick={handleRetry}>
              <RotateCcw size={15} /> {isAdminPreview ? 'Reset Preview' : 'Retry Assessment'}
            </button>
          )
        ) : (
          <button type="button" className="btn btn-secondary" disabled>
            <Lock size={14} /> Submission Unavailable
          </button>
        )}
      </div>
    </div>
  );
}
