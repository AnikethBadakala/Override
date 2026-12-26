import { useEffect, useState } from 'react';
import { ClipboardCheck, RefreshCw } from 'lucide-react';
import { EmptyState, LoadingState } from '../../components/SharedUI';
import { fetchAdminAssessmentSummaries, type AdminAssessmentSummaryItem } from './userDataApi';

function categoryLabel(cat: string): string {
  switch (cat) {
    case 'mcq':
      return 'MCQ';
    case 'code_snippets':
      return 'Code Snippets';
    case 'scenario_based':
      return 'Scenario-Based';
    default:
      return cat;
  }
}

export function AdminAssessmentSummariesPanel() {
  const [rows, setRows] = useState<AdminAssessmentSummaryItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const data = await fetchAdminAssessmentSummaries(undefined, signal);
      setRows(data);
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load assessment summaries.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  };

  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
  }, []);

  return (
    <section className="bento-card">
      <div className="bento-card-header" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
        <div>
          <h2>Independent Assessment Summaries</h2>
          <p className="stat-subtext" style={{ marginTop: '0.2rem' }}>
            Aggregate progress and scores only. Private uploaded questions and descriptive answers are never exposed here.
          </p>
        </div>
        <button type="button" className="btn btn-secondary btn-sm" onClick={() => void load()} disabled={loading}>
          <RefreshCw size={14} /> Refresh
        </button>
      </div>

      {error ? <div className="admin-inline-error" role="alert">{error}</div> : null}

      {loading ? (
        <LoadingState label="Loading assessment summaries..." />
      ) : rows.length === 0 ? (
        <EmptyState
          icon={<ClipboardCheck size={22} />}
          title="No independent assessment activity yet"
          description="Summaries will appear here once learners attempt private assessments."
        />
      ) : (
        <div className="data-table-wrap">
          <table className="data-table">
            <thead>
              <tr>
                <th>Learner</th>
                <th>Subject</th>
                <th>Category</th>
                <th className="col-num">Attempts</th>
                <th className="col-num">Latest</th>
                <th className="col-num">Best</th>
                <th>Scoring</th>
                <th>Last Activity</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={`${row.userId}-${row.subjectName}-${row.category}`}>
                  <td><strong>{row.displayName}</strong></td>
                  <td>{row.subjectName}</td>
                  <td><span className="badge badge-neutral">{categoryLabel(row.category)}</span></td>
                  <td className="col-num">{row.attemptCount}</td>
                  <td className="col-num">{row.latestScorePercent !== null ? `${row.latestScorePercent}%` : '—'}</td>
                  <td className="col-num">{row.bestScorePercent !== null ? `${row.bestScorePercent}%` : '—'}</td>
                  <td>
                    <span className={`badge ${row.scoringMethod === 'SelfAssessed' ? 'badge-peach' : 'badge-lavender'}`}>
                      {row.scoringMethod === 'SelfAssessed' ? 'Self-Assessed' : 'Automatic'}
                    </span>
                  </td>
                  <td>{new Date(row.lastAssessmentAtUtc).toLocaleDateString()}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
