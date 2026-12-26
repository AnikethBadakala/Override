import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ClipboardCheck, Eye, Play, RotateCcw, Search, X } from 'lucide-react';
import { EmptyState, LoadingState } from '../../components/SharedUI';
import { fetchAssessmentHistoryGrouped, startAssessmentAttempt } from './assessmentApi';
import { formatCategoryLabel, formatDuration } from './AssessmentContentParts';
import type { SubjectHistoryGroup } from './assessmentTypes';
import './assessments.css';

export function AssessmentHistoryView({ onToast }: { onToast?: (msg: string) => void }) {
  const navigate = useNavigate();
  const [groups, setGroups] = useState<SubjectHistoryGroup[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [category, setCategory] = useState('');
  const [difficulty, setDifficulty] = useState('');
  const [sortBy, setSortBy] = useState('recent');
  const [retryingId, setRetryingId] = useState<string | null>(null);

  const load = useCallback(async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAssessmentHistoryGrouped(
        {
          search: search.trim() || undefined,
          category: category || undefined,
          difficulty: difficulty || undefined,
          sortBy,
        },
        signal,
      );
      setGroups(data);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load assessment history.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [search, category, difficulty, sortBy]);

  useEffect(() => {
    const controller = new AbortController();
    const timer = window.setTimeout(() => void load(controller.signal), 180);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [load]);

  const handleRetake = async (assessmentId: string) => {
    setRetryingId(assessmentId);
    try {
      const ws = await startAssessmentAttempt(assessmentId);
      navigate(`/assessments/attempts/${ws.attemptId}`);
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Unable to start a new attempt.';
      if (onToast) onToast(msg);
      else setError(msg);
    } finally {
      setRetryingId(null);
    }
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="filter-toolbar">
        <div className="search-control">
          <Search size={15} className="search-control-icon" />
          <input
            type="text"
            className="form-input"
            placeholder="Search by subject or assessment title..."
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
        <select className="form-input" value={category} onChange={(e) => setCategory(e.target.value)}>
          <option value="">All Categories</option>
          <option value="mcq">MCQ</option>
          <option value="code_snippets">Code Snippets</option>
          <option value="scenario_based">Scenario-Based</option>
        </select>
        <select className="form-input" value={difficulty} onChange={(e) => setDifficulty(e.target.value)}>
          <option value="">All Difficulties</option>
          <option value="beginner">Beginner</option>
          <option value="intermediate">Intermediate</option>
          <option value="advanced">Advanced</option>
        </select>
        <select className="form-input" value={sortBy} onChange={(e) => setSortBy(e.target.value)}>
          <option value="recent">Sort: Most Recent</option>
          <option value="score">Sort: Best Score</option>
          <option value="subject">Sort: Subject Name</option>
        </select>
      </div>

      {error ? (
        <div className="admin-inline-error" role="alert">
          {error}
        </div>
      ) : null}

      {loading ? (
        <LoadingState label="Loading assessment history..." />
      ) : groups.length === 0 ? (
        <EmptyState
          icon={<ClipboardCheck size={22} />}
          title="No independent assessment attempts yet"
          description="Upload and complete an assessment in the Assessments module to track scores by subject here."
          action={
            <Link to="/assessments" className="btn btn-primary btn-sm">
              Go to Assessments
            </Link>
          }
        />
      ) : (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
          {groups.map((group) => (
            <div key={group.subjectNameNormalized} className="history-subject-group">
              <div className="history-subject-header">
                <div>
                  <h3 style={{ fontSize: '1.05rem', fontWeight: 700 }}>{group.subjectName}</h3>
                  <span style={{ fontSize: '0.78rem', color: 'var(--color-text-secondary)' }}>
                    {group.totalAttempts} attempt{group.totalAttempts === 1 ? '' : 's'} ·{' '}
                    {group.completedAttempts} completed
                  </span>
                </div>
                <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap' }}>
                  <span className="badge badge-lavender">
                    Latest: {group.latestScorePercent !== null ? `${group.latestScorePercent}%` : '—'}
                  </span>
                  <span className="badge badge-success">
                    Best: {group.bestScorePercent !== null ? `${group.bestScorePercent}%` : '—'}
                  </span>
                </div>
              </div>

              <div style={{ display: 'flex', flexDirection: 'column', gap: '0.5rem' }}>
                {group.attempts.map((att) => (
                  <div key={att.attemptId} className="history-attempt-row">
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.2rem', minWidth: 0 }}>
                      <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '0.45rem' }}>
                        <strong>{formatCategoryLabel(att.category)}</strong>
                        <span style={{ fontSize: '0.84rem', color: 'var(--color-text-secondary)' }}>
                          {att.assessmentTitle} · Attempt {att.attemptNumber}
                        </span>
                        <span className="badge badge-neutral">{att.difficulty}</span>
                        {att.assessmentIsRemoved ? (
                          <span className="badge badge-neutral">File Removed</span>
                        ) : null}
                      </div>
                      <span style={{ fontSize: '0.78rem', color: 'var(--color-text-muted)' }}>
                        {new Date(att.completedAtUtc ?? att.startedAtUtc).toLocaleString()} ·{' '}
                        {formatDuration(att.elapsedSeconds)}
                        {att.status === 'Completed' ? ` · ${att.earnedMarks}/${att.totalMarks} marks` : ''}
                      </span>
                    </div>

                    <div style={{ display: 'flex', alignItems: 'center', gap: '0.45rem', flexWrap: 'wrap' }}>
                      {att.status === 'InProgress' ? (
                        <>
                          <span className="badge badge-warning">In Progress</span>
                          <Link to={`/assessments/attempts/${att.attemptId}`} className="btn btn-primary btn-sm">
                            <Play size={13} /> Resume
                          </Link>
                        </>
                      ) : att.status === 'AwaitingSelfEvaluation' ? (
                        <>
                          <span className="badge badge-peach">Self-Eval Pending</span>
                          <Link to={`/assessments/attempts/${att.attemptId}/result`} className="btn btn-peach btn-sm">
                            Self-Evaluate
                          </Link>
                        </>
                      ) : (
                        <>
                          <span
                            className={`badge ${
                              att.scoringMethod === 'SelfAssessed'
                                ? 'badge-peach'
                                : att.passed === false
                                  ? 'badge-danger'
                                  : 'badge-success'
                            }`}
                          >
                            {att.scorePercent}%
                            {att.scoringMethod === 'SelfAssessed' ? ' · Self-Assessed' : ''}
                            {att.passed !== null ? (att.passed ? ' · Pass' : ' · Fail') : ''}
                          </span>
                          <Link
                            to={`/assessments/attempts/${att.attemptId}/result`}
                            className="btn btn-secondary btn-sm"
                          >
                            <Eye size={13} /> Review
                          </Link>
                        </>
                      )}

                      {!att.assessmentIsRemoved ? (
                        <button
                          type="button"
                          className="btn btn-ghost btn-sm"
                          disabled={retryingId === att.assessmentId}
                          onClick={() => void handleRetake(att.assessmentId)}
                          title="Start a new independent attempt"
                        >
                          <RotateCcw size={13} /> Retake
                        </button>
                      ) : null}
                    </div>
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
