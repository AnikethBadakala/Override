import { useState } from 'react';
import { CheckCircle2, RotateCcw, XCircle } from 'lucide-react';
import type { LessonAssessment } from '../../types/lesson';

interface AssessmentPanelProps {
  assessment: LessonAssessment;
  levelLabel: string;
  onPass: () => void;
}

export function AssessmentPanel({ assessment, levelLabel, onPass }: AssessmentPanelProps) {
  const [answers, setAnswers] = useState<Record<string, number>>({});
  const [submitted, setSubmitted] = useState(false);

  const total = assessment.questions.length;
  const answeredCount = Object.keys(answers).length;
  const correctCount = assessment.questions.reduce(
    (sum, q) => sum + (answers[q.id] === q.correctIndex ? 1 : 0),
    0,
  );
  const scorePercent = total > 0 ? Math.round((correctCount / total) * 100) : 0;
  const passed = total > 0 && correctCount / total >= assessment.passPercent / 100;

  const handleSubmit = () => {
    setSubmitted(true);
    if (passed) onPass();
  };

  const handleRetry = () => {
    setAnswers({});
    setSubmitted(false);
  };

  return (
    <div className="assessment-panel">
      <div className="assessment-header">
        <div>
          <span className="badge badge-lavender">Local Demo Assessment</span>
          <h2>{levelLabel} Assessment</h2>
          <p className="assessment-sub">
            Pass threshold: <strong>{assessment.passPercent}%</strong> ({total} questions). In
            production, grading runs server-side and answer keys are hidden until submission.
          </p>
        </div>

        {submitted ? (
          <div className={`score-pill ${passed ? 'passed' : 'failed'}`}>
            {passed ? <CheckCircle2 size={18} /> : <XCircle size={18} />}
            <span>
              {correctCount}/{total} ({scorePercent}%) · {passed ? 'Passed' : 'Retry needed'}
            </span>
          </div>
        ) : null}
      </div>

      <div className="assessment-questions">
        {assessment.questions.map((q, qIdx) => {
          const picked = answers[q.id];
          const qCorrect = picked === q.correctIndex;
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
                  if (submitted) {
                    if (optIdx === q.correctIndex) stateClass = 'correct';
                    else if (isSelected) stateClass = 'incorrect';
                  } else if (isSelected) {
                    stateClass = 'selected';
                  }

                  return (
                    <label key={opt} className={`mcq-option ${stateClass}`}>
                      <input
                        type="radio"
                        name={q.id}
                        value={optIdx}
                        checked={isSelected}
                        disabled={submitted}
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

              {submitted ? (
                <p className={`mcq-feedback ${qCorrect ? 'ok' : 'err'}`}>
                  <strong>{qCorrect ? 'Correct.' : 'Incorrect.'}</strong> {q.explanation}
                </p>
              ) : null}
            </fieldset>
          );
        })}
      </div>

      <div className="assessment-actions">
        {!submitted ? (
          <button
            type="button"
            className="btn btn-primary"
            disabled={answeredCount < total}
            onClick={handleSubmit}
          >
            Submit Assessment ({answeredCount}/{total})
          </button>
        ) : (
          <button type="button" className="btn btn-secondary" onClick={handleRetry}>
            <RotateCcw size={15} /> Retry Assessment
          </button>
        )}
      </div>
    </div>
  );
}
