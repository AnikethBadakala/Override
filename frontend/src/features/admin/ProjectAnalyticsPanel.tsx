import { useEffect, useState } from 'react';
import { CheckCircle2, FolderGit2, Users } from 'lucide-react';
import { fetchProjectAnalytics } from '../projects/projectApi';
import type { ProjectAnalyticsResponse } from '../projects/projectTypes';
import { StatCard } from '../../components/DashboardWidgets';
import { EmptyState, LoadingState } from '../../components/SharedUI';

export function ProjectAnalyticsPanel() {
  const [data, setData] = useState<ProjectAnalyticsResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setLoading(true);
    fetchProjectAnalytics()
      .then(setData)
      .catch((err) => setError(err instanceof Error ? err.message : 'Unable to load project analytics.'))
      .finally(() => setLoading(false));
  }, []);

  if (loading) return <LoadingState label="Loading AI Project Lab analytics..." />;
  if (error) return <div className="admin-inline-error">{error}</div>;
  if (!data) return null;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="stats-row">
        <StatCard label="Projects Started" value={data.totalStarted} subtext={`${data.inProgressCount} in progress`} icon={<Users size={20} />} tone="lavender" />
        <StatCard label="Completed Projects" value={data.completedCount} subtext="Learner-confirmed" icon={<CheckCircle2 size={20} />} tone="mint" />
        <StatCard label="C# / .NET Track" value={data.dotnetCount} subtext="Selected language" icon={<FolderGit2 size={20} />} tone="peach" />
        <StatCard label="Python Track" value={data.pythonCount} subtext="Selected language" icon={<FolderGit2 size={20} />} tone="neutral" />
      </div>

      <section className="bento-card">
        <div className="bento-card-header">
          <h2>Learner Project Progress</h2>
          <span className="stat-subtext">Measured from learner-confirmed milestones (local coding time is not tracked)</span>
        </div>
        {data.records.length === 0 ? (
          <EmptyState title="No learner project activity yet" description="Progress appears here once learners start a project in AI Project Lab." />
        ) : (
          <div className="data-table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Learner</th>
                  <th>Project</th>
                  <th>Language</th>
                  <th>Completed Tasks</th>
                  <th>Status</th>
                  <th>Last Activity</th>
                </tr>
              </thead>
              <tbody>
                {data.records.map((r) => (
                  <tr key={`${r.userId}-${r.projectId}`}>
                    <td><strong>{r.learnerName}</strong></td>
                    <td>{r.projectTitle} <span className="stat-subtext">(Rev {r.currentRevision})</span></td>
                    <td>{r.selectedLanguage === 'dotnet' ? 'C# / .NET' : 'Python'}</td>
                    <td>{r.completedTasks}</td>
                    <td>
                      <span className={`badge ${r.status === 'Completed' ? 'badge-success' : 'badge-peach'}`}>
                        {r.status}
                      </span>
                    </td>
                    <td>{new Date(r.lastAccessedAtUtc).toLocaleDateString()}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
