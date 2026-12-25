import { useCallback, useEffect, useState } from 'react';
import { BarChart3, Clock, Info, RefreshCw, Search, Trophy, Users } from 'lucide-react';
import {
  fetchAdminAnalyticsLearnerDetail,
  fetchAdminAnalyticsLearners,
  fetchAdminAnalyticsOverview,
  fetchAdminAnalyticsTopicRankings,
  fetchAdminAnalyticsTopics,
  fetchAdminAnalyticsTopicSections,
} from '../../lib/api';
import type {
  AdminAnalyticsOverview,
  AdminLearnerDetail,
  AdminLearnerSummary,
  AdminTopicAnalytics,
  AdminTopicRankings,
  PagedResponse,
  SectionEngagementItem,
} from '../../types';
import { StatCard } from '../../components/DashboardWidgets';
import { EmptyState, LoadingState, Modal } from '../../components/SharedUI';

type AnalyticsSubView = 'overview' | 'learners' | 'topics' | 'rankings';

export function formatDuration(seconds: number, hasData = true): string {
  if (!hasData && seconds <= 0) return 'Not recorded';
  if (seconds <= 0) return '0m';
  const hrs = Math.floor(seconds / 3600);
  const mins = Math.floor((seconds % 3600) / 60);
  const secs = seconds % 60;
  if (hrs > 0) return `${hrs}h ${mins}m`;
  if (mins > 0) return `${mins}m ${secs}s`;
  return `${secs}s`;
}

export function LearningAnalyticsPanel() {
  const [subView, setSubView] = useState<AnalyticsSubView>('overview');
  const [range, setRange] = useState<'today' | '7d' | '30d' | 'all' | 'custom'>('30d');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');

  // Overview state
  const [overview, setOverview] = useState<AdminAnalyticsOverview | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(true);
  const [overviewError, setOverviewError] = useState<string | null>(null);
  const [showDefs, setShowDefs] = useState(false);

  // Learners state
  const [learnerQ, setLearnerQ] = useState('');
  const [learnerRole, setLearnerRole] = useState('');
  const [learnerStatus, setLearnerStatus] = useState('');
  const [learnerSort, setLearnerSort] = useState('recent');
  const [learnerPageNum, setLearnerPageNum] = useState(1);
  const [learnersPage, setLearnersPage] = useState<PagedResponse<AdminLearnerSummary> | null>(null);
  const [learnersLoading, setLearnersLoading] = useState(false);

  // Learner detail modal
  const [detailTarget, setDetailTarget] = useState<AdminLearnerSummary | null>(null);
  const [learnerDetail, setLearnerDetail] = useState<AdminLearnerDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  // Topics state
  const [topicQ, setTopicQ] = useState('');
  const [topicSort, setTopicSort] = useState('learners');
  const [topicPageNum, setTopicPageNum] = useState(1);
  const [topicsPage, setTopicsPage] = useState<PagedResponse<AdminTopicAnalytics> | null>(null);
  const [topicsLoading, setTopicsLoading] = useState(false);
  const [sectionTopic, setSectionTopic] = useState<AdminTopicAnalytics | null>(null);
  const [sectionRows, setSectionRows] = useState<SectionEngagementItem[]>([]);
  const [sectionLoading, setSectionLoading] = useState(false);

  // Rankings state
  const [rankings, setRankings] = useState<AdminTopicRankings | null>(null);
  const [rankingsLoading, setRankingsLoading] = useState(false);

  const rangeParams = {
    range,
    from: range === 'custom' && fromDate ? fromDate : undefined,
    to: range === 'custom' && toDate ? toDate : undefined,
  };

  const loadOverview = useCallback(async () => {
    setOverviewLoading(true);
    setOverviewError(null);
    try {
      const data = await fetchAdminAnalyticsOverview(rangeParams);
      setOverview(data);
    } catch (err) {
      setOverviewError(err instanceof Error ? err.message : 'Unable to load analytics overview.');
    } finally {
      setOverviewLoading(false);
    }
  }, [range, fromDate, toDate]);

  const loadLearners = useCallback(async () => {
    setLearnersLoading(true);
    try {
      const res = await fetchAdminAnalyticsLearners({
        q: learnerQ.trim() || undefined,
        role: learnerRole || undefined,
        status: learnerStatus || undefined,
        sort: learnerSort,
        page: learnerPageNum,
        pageSize: 15,
      });
      setLearnersPage(res);
    } finally {
      setLearnersLoading(false);
    }
  }, [learnerQ, learnerRole, learnerStatus, learnerSort, learnerPageNum]);

  const loadTopics = useCallback(async () => {
    setTopicsLoading(true);
    try {
      const res = await fetchAdminAnalyticsTopics({
        ...rangeParams,
        q: topicQ.trim() || undefined,
        sort: topicSort,
        page: topicPageNum,
        pageSize: 15,
      });
      setTopicsPage(res);
    } finally {
      setTopicsLoading(false);
    }
  }, [range, fromDate, toDate, topicQ, topicSort, topicPageNum]);

  const loadRankings = useCallback(async () => {
    setRankingsLoading(true);
    try {
      const res = await fetchAdminAnalyticsTopicRankings(rangeParams);
      setRankings(res);
    } finally {
      setRankingsLoading(false);
    }
  }, [range, fromDate, toDate]);

  useEffect(() => {
    if (subView === 'overview') void loadOverview();
    if (subView === 'learners') void loadLearners();
    if (subView === 'topics') void loadTopics();
    if (subView === 'rankings') void loadRankings();
  }, [subView, loadOverview, loadLearners, loadTopics, loadRankings]);

  const openLearnerDetail = async (learner: AdminLearnerSummary) => {
    setDetailTarget(learner);
    setDetailLoading(true);
    setLearnerDetail(null);
    try {
      const d = await fetchAdminAnalyticsLearnerDetail(learner.userId, rangeParams);
      setLearnerDetail(d);
    } finally {
      setDetailLoading(false);
    }
  };

  const openSectionBreakdown = async (topic: AdminTopicAnalytics) => {
    setSectionTopic(topic);
    setSectionLoading(true);
    setSectionRows([]);
    try {
      const rows = await fetchAdminAnalyticsTopicSections(topic.topicId, rangeParams);
      setSectionRows(rows);
    } finally {
      setSectionLoading(false);
    }
  };

  const maxTrendSeconds = Math.max(1, ...(overview?.dailyTrend.map((d) => d.recordedSeconds) ?? [1]));
  const maxTrendActive = Math.max(1, ...(overview?.dailyTrend.map((d) => d.activeLearners) ?? [1]));

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="bento-card" style={{ display: 'flex', flexWrap: 'wrap', gap: '0.75rem', alignItems: 'center', justifyContent: 'space-between' }}>
        <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
          {(
            [
              ['overview', 'Overview', BarChart3],
              ['learners', 'Learners', Users],
              ['topics', 'Topics', Clock],
              ['rankings', 'Rankings', Trophy],
            ] as const
          ).map(([key, label, Icon]) => (
            <button
              key={key}
              type="button"
              className={`btn btn-sm ${subView === key ? 'btn-primary' : 'btn-secondary'}`}
              onClick={() => setSubView(key)}
            >
              <Icon size={14} /> {label}
            </button>
          ))}
        </div>

        <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap', alignItems: 'center' }}>
          <select
            className="form-input"
            value={range}
            onChange={(e) => setRange(e.target.value as typeof range)}
            aria-label="Analytics date range"
          >
            <option value="today">Today</option>
            <option value="7d">Last 7 days</option>
            <option value="30d">Last 30 days</option>
            <option value="all">All time</option>
            <option value="custom">Custom range</option>
          </select>
          {range === 'custom' ? (
            <>
              <input type="date" className="form-input" value={fromDate} onChange={(e) => setFromDate(e.target.value)} aria-label="From date" />
              <input type="date" className="form-input" value={toDate} onChange={(e) => setToDate(e.target.value)} aria-label="To date" />
            </>
          ) : null}
          <button
            type="button"
            className="btn btn-secondary btn-sm"
            onClick={() => {
              if (subView === 'overview') void loadOverview();
              if (subView === 'learners') void loadLearners();
              if (subView === 'topics') void loadTopics();
              if (subView === 'rankings') void loadRankings();
            }}
          >
            <RefreshCw size={13} /> Refresh
          </button>
        </div>
      </div>

      {subView === 'overview' ? (
        overviewLoading ? (
          <LoadingState label="Loading platform analytics..." />
        ) : overviewError ? (
          <EmptyState title="Unable to load analytics" description={overviewError} />
        ) : overview ? (
          <>
            <div className="stats-row">
              <StatCard
                label="Registered Users"
                value={overview.totalRegisteredUsers.toLocaleString()}
                subtext={`${overview.activeLearners} active in range`}
                icon={<Users size={20} />}
                tone="lavender"
              />
              <StatCard
                label="Active Learners (D / W / M)"
                value={`${overview.dailyActiveLearners} / ${overview.weeklyActiveLearners} / ${overview.monthlyActiveLearners}`}
                subtext="Meaningful learning activity only"
                icon={<BarChart3 size={20} />}
                tone="sky"
              />
              <StatCard
                label="Recorded Learning Time"
                value={formatDuration(overview.totalRecordedSeconds, overview.hasRecordedTimeData)}
                subtext={overview.hasRecordedTimeData ? `Avg ${formatDuration(overview.avgSecondsPerActiveLearner)} / learner` : 'Starts recording when active'}
                icon={<Clock size={20} />}
                tone="amber"
              />
              <StatCard
                label="Assessment Pass Rate"
                value={overview.assessmentsAttempted > 0 ? `${overview.assessmentPassRate}%` : '—'}
                subtext={`${overview.assessmentsPassed}/${overview.assessmentsAttempted} passed`}
                icon={<Trophy size={20} />}
                tone="mint"
              />
            </div>

            <div className="bento-card" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(140px, 1fr))', gap: '0.75rem' }}>
              <div><span className="stat-label">Topics Started</span><div className="stat-value">{overview.topicsStarted}</div></div>
              <div><span className="stat-label">Levels Completed</span><div className="stat-value">{overview.topicsCompleted}</div></div>
              <div><span className="stat-label">Topics Mastered</span><div className="stat-value">{overview.topicsMastered}</div></div>
              <div><span className="stat-label">Sections Completed</span><div className="stat-value">{overview.sectionsCompleted}</div></div>
            </div>

            <div className="bento-grid-main">
              <div className="bento-card span-6">
                <h3 style={{ marginTop: 0, fontSize: '0.98rem' }}>Daily Learning Time Trend</h3>
                {!overview.hasRecordedTimeData ? (
                  <p className="page-subtitle">No active engagement heartbeats recorded yet in this date range.</p>
                ) : (
                  <div style={{ display: 'flex', alignItems: 'flex-end', gap: 3, height: 140, paddingTop: '0.5rem' }}>
                    {overview.dailyTrend.map((pt) => {
                      const pct = Math.max(pt.recordedSeconds > 0 ? 6 : 1, Math.round((pt.recordedSeconds / maxTrendSeconds) * 100));
                      return (
                        <div
                          key={pt.date}
                          title={`${pt.date}: ${formatDuration(pt.recordedSeconds)}`}
                          style={{
                            flex: 1,
                            height: `${pct}%`,
                            borderRadius: '4px 4px 0 0',
                            background: pt.recordedSeconds > 0 ? 'var(--color-lavender)' : 'var(--color-surface-subtle)',
                          }}
                        />
                      );
                    })}
                  </div>
                )}
              </div>

              <div className="bento-card span-6">
                <h3 style={{ marginTop: 0, fontSize: '0.98rem' }}>Active Learners Trend</h3>
                {overview.dailyTrend.every((d) => d.activeLearners === 0) ? (
                  <p className="page-subtitle">No active learner events in this date range.</p>
                ) : (
                  <div style={{ display: 'flex', alignItems: 'flex-end', gap: 3, height: 140, paddingTop: '0.5rem' }}>
                    {overview.dailyTrend.map((pt) => {
                      const pct = Math.max(pt.activeLearners > 0 ? 8 : 1, Math.round((pt.activeLearners / maxTrendActive) * 100));
                      return (
                        <div
                          key={pt.date}
                          title={`${pt.date}: ${pt.activeLearners} active learner(s)`}
                          style={{
                            flex: 1,
                            height: `${pct}%`,
                            borderRadius: '4px 4px 0 0',
                            background: pt.activeLearners > 0 ? 'var(--color-mint)' : 'var(--color-surface-subtle)',
                          }}
                        />
                      );
                    })}
                  </div>
                )}
              </div>

              <div className="bento-card span-6">
                <h3 style={{ marginTop: 0, fontSize: '0.98rem' }}>Engagement by Difficulty Level</h3>
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem' }}>
                  {overview.difficultyDistribution.map((d) => {
                    const total = Math.max(1, overview.difficultyDistribution.reduce((s, x) => s + x.recordedSeconds, 0));
                    const pct = Math.round((d.recordedSeconds / total) * 100);
                    return (
                      <div key={d.difficultyLevel}>
                        <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.82rem', marginBottom: 4 }}>
                          <strong style={{ textTransform: 'capitalize' }}>{d.difficultyLevel}</strong>
                          <span>{formatDuration(d.recordedSeconds, overview.hasRecordedTimeData)} ({pct}%)</span>
                        </div>
                        <div style={{ height: 8, background: 'var(--color-surface-subtle)', borderRadius: 99, overflow: 'hidden' }}>
                          <div style={{ width: `${pct}%`, height: '100%', background: d.difficultyLevel === 'advanced' ? 'var(--color-coral)' : d.difficultyLevel === 'intermediate' ? 'var(--color-amber)' : 'var(--color-mint)' }} />
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>

              <div className="bento-card span-6">
                <h3 style={{ marginTop: 0, fontSize: '0.98rem' }}>Topic Completion Distribution</h3>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(2, minmax(0, 1fr))', gap: '0.65rem' }}>
                  {overview.completionDistribution.map((c) => (
                    <div key={c.label} style={{ padding: '0.65rem 0.75rem', borderRadius: 'var(--radius-md)', background: 'var(--color-surface-muted)', border: '1px solid var(--color-border)' }}>
                      <div className="stat-label">{c.label}</div>
                      <div style={{ fontSize: '1.2rem', fontWeight: 700 }}>{c.count}</div>
                    </div>
                  ))}
                </div>
              </div>
            </div>

            <div className="bento-card">
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                onClick={() => setShowDefs((v) => !v)}
              >
                <Info size={14} /> {showDefs ? 'Hide' : 'Show'} Metric Definitions
              </button>
              {showDefs ? (
                <dl style={{ marginTop: '0.75rem', display: 'grid', gap: '0.5rem', fontSize: '0.84rem' }}>
                  {Object.entries(overview.metricDefinitions).map(([key, def]) => (
                    <div key={key}>
                      <dt style={{ fontWeight: 700 }}>{key}</dt>
                      <dd style={{ margin: '0.1rem 0 0', color: 'var(--color-text-secondary)' }}>{def}</dd>
                    </div>
                  ))}
                </dl>
              ) : null}
            </div>
          </>
        ) : null
      ) : null}

      {subView === 'learners' ? (
        <div className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.6rem' }}>
            <div style={{ position: 'relative', flex: '1 1 200px' }}>
              <Search size={14} style={{ position: 'absolute', left: 10, top: 11, color: 'var(--color-text-muted)' }} />
              <input className="form-input" style={{ width: '100%', paddingLeft: '2rem' }} placeholder="Search learners..." value={learnerQ} onChange={(e) => { setLearnerQ(e.target.value); setLearnerPageNum(1); }} />
            </div>
            <select className="form-input" value={learnerRole} onChange={(e) => { setLearnerRole(e.target.value); setLearnerPageNum(1); }}>
              <option value="">All Roles</option>
              <option value="Learner">Learner</option>
              <option value="Admin">Admin</option>
            </select>
            <select className="form-input" value={learnerStatus} onChange={(e) => { setLearnerStatus(e.target.value); setLearnerPageNum(1); }}>
              <option value="">All Status</option>
              <option value="active">Active</option>
              <option value="inactive">Inactive</option>
            </select>
            <select className="form-input" value={learnerSort} onChange={(e) => { setLearnerSort(e.target.value); setLearnerPageNum(1); }}>
              <option value="recent">Recent Activity</option>
              <option value="time">Learning Time</option>
              <option value="mastered">Topics Mastered</option>
              <option value="completed">Topics Completed</option>
              <option value="xp">XP</option>
              <option value="passrate">Assessment Pass Rate</option>
            </select>
          </div>

          {learnersLoading ? (
            <LoadingState label="Loading learner analytics..." />
          ) : !learnersPage || learnersPage.items.length === 0 ? (
            <EmptyState title="No learners found" description="Try adjusting your search or filter criteria." />
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="admin-table">
                <thead>
                  <tr>
                    <th>Learner</th>
                    <th>Role</th>
                    <th>Status</th>
                    <th>Last Activity</th>
                    <th>Time</th>
                    <th>Streak</th>
                    <th>XP / Lvl</th>
                    <th>Mastered</th>
                    <th>Pass Rate</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  {learnersPage.items.map((l) => (
                    <tr key={l.userId}>
                      <td><strong>{l.displayName}</strong></td>
                      <td><span className="badge badge-neutral">{l.role}</span></td>
                      <td><span className={`badge ${l.isActive ? 'badge-success' : 'badge-danger'}`}>{l.isActive ? 'Active' : 'Inactive'}</span></td>
                      <td>{l.lastLearningActivityUtc ? new Date(l.lastLearningActivityUtc).toLocaleDateString() : '—'}</td>
                      <td>{formatDuration(l.totalRecordedSeconds, l.hasRecordedTime)}</td>
                      <td>{l.currentStreak}d</td>
                      <td>{l.totalXp} (L{l.level})</td>
                      <td>{l.topicsMastered}</td>
                      <td>{l.assessmentAttempts > 0 ? `${l.assessmentPassRate}% (${l.assessmentAttempts})` : '—'}</td>
                      <td>
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openLearnerDetail(l)}>
                          Details
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : null}

      {subView === 'topics' ? (
        <div className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '0.85rem' }}>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.6rem' }}>
            <input className="form-input" style={{ flex: '1 1 220px' }} placeholder="Search topics..." value={topicQ} onChange={(e) => { setTopicQ(e.target.value); setTopicPageNum(1); }} />
            <select className="form-input" value={topicSort} onChange={(e) => { setTopicSort(e.target.value); setTopicPageNum(1); }}>
              <option value="learners">Unique Learners</option>
              <option value="time">Total Learning Time</option>
              <option value="completed">Most Completed</option>
              <option value="mastered">Most Mastered</option>
              <option value="bookmarks">Most Bookmarked</option>
              <option value="failurerate">Highest Failure Rate</option>
            </select>
          </div>
          {topicsLoading ? (
            <LoadingState label="Loading topic analytics..." />
          ) : !topicsPage || topicsPage.items.length === 0 ? (
            <EmptyState title="No topic analytics" description="Published and active topics will appear here." />
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="admin-table">
                <thead>
                  <tr>
                    <th>Topic</th>
                    <th>Learners</th>
                    <th>Started</th>
                    <th>Completed</th>
                    <th>Mastered</th>
                    <th>Time</th>
                    <th>Bookmarks</th>
                    <th>Pass / Fail</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  {topicsPage.items.map((t) => (
                    <tr key={t.topicId}>
                      <td>
                        <strong>{t.title}</strong>
                        <div className="stat-subtext">{t.categoryName ?? ''}{t.collectionName ? ` · ${t.collectionName}` : ''}</div>
                      </td>
                      <td>{t.uniqueLearners}</td>
                      <td>{t.learnersStarted}</td>
                      <td>{t.learnersCompleted} ({t.completionRate}%)</td>
                      <td>{t.learnersMastered}</td>
                      <td>{formatDuration(t.totalRecordedSeconds, t.totalRecordedSeconds > 0)}</td>
                      <td>{t.bookmarkCount}</td>
                      <td>{t.assessmentAttempts > 0 ? `${t.assessmentPassRate}% / ${t.assessmentFailureRate}%` : '—'}</td>
                      <td>
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openSectionBreakdown(t)}>
                          Sections
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : null}

      {subView === 'rankings' ? (
        rankingsLoading ? (
          <LoadingState label="Loading topic rankings..." />
        ) : !rankings ? (
          <EmptyState title="No rankings available" description="Data will populate as learners engage with topics." />
        ) : (
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(280px, 1fr))', gap: '1rem' }}>
            <RankingCard title="Most Studied by Unique Learners" items={rankings.mostStudiedByLearners} format={(t) => `${t.uniqueLearners} learners`} />
            <RankingCard title="Most Studied by Learning Time" items={rankings.mostStudiedByTime} format={(t) => formatDuration(t.totalRecordedSeconds, t.totalRecordedSeconds > 0)} />
            <RankingCard title="Most Completed Topics" items={rankings.mostCompleted} format={(t) => `${t.learnersCompleted} completed`} />
            <RankingCard title="Most Mastered Topics" items={rankings.mostMastered} format={(t) => `${t.learnersMastered} mastered`} />
            <RankingCard title="Most Bookmarked Topics" items={rankings.mostBookmarked} format={(t) => `${t.bookmarkCount} saved`} />
            <RankingCard title="Highest Assessment Failure Rate" items={rankings.highestFailureRate} format={(t) => `${t.assessmentFailureRate}% fail (${t.assessmentAttempts})`} />
          </div>
        )
      ) : null}

      <Modal
        open={Boolean(detailTarget)}
        title={detailTarget ? `Learner Analytics: ${detailTarget.displayName}` : 'Learner Details'}
        onClose={() => setDetailTarget(null)}
      >
        {detailLoading ? (
          <LoadingState label="Loading learner detail..." />
        ) : learnerDetail ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', gap: '0.5rem' }}>
              <div className="bento-card" style={{ padding: '0.7rem' }}><span className="stat-label">Today</span><div style={{ fontWeight: 700 }}>{formatDuration(learnerDetail.dailyRecordedSeconds, learnerDetail.dailyRecordedSeconds > 0)}</div></div>
              <div className="bento-card" style={{ padding: '0.7rem' }}><span className="stat-label">7 Days</span><div style={{ fontWeight: 700 }}>{formatDuration(learnerDetail.weeklyRecordedSeconds, learnerDetail.weeklyRecordedSeconds > 0)}</div></div>
              <div className="bento-card" style={{ padding: '0.7rem' }}><span className="stat-label">30 Days</span><div style={{ fontWeight: 700 }}>{formatDuration(learnerDetail.monthlyRecordedSeconds, learnerDetail.monthlyRecordedSeconds > 0)}</div></div>
            </div>
            <div>
              <strong>Active Days in Range:</strong> {learnerDetail.activeDaysInRange} · <strong>Sections Completed:</strong> {learnerDetail.sectionsCompletedTotal}
            </div>
            {learnerDetail.timeByTopic.length > 0 ? (
              <div>
                <h4 style={{ marginBottom: '0.35rem' }}>Time Spent per Topic</h4>
                <ul style={{ margin: 0, paddingLeft: '1.1rem', fontSize: '0.86rem' }}>
                  {learnerDetail.timeByTopic.slice(0, 8).map((tt) => (
                    <li key={tt.topicId}>{tt.topicTitle}: <strong>{formatDuration(tt.recordedSeconds)}</strong></li>
                  ))}
                </ul>
              </div>
            ) : null}
            {learnerDetail.topicProgress.length > 0 ? (
              <div>
                <h4 style={{ marginBottom: '0.35rem' }}>Topic Progress (Revision-Aware)</h4>
                <div style={{ maxHeight: 180, overflowY: 'auto', fontSize: '0.82rem' }}>
                  {learnerDetail.topicProgress.slice(0, 12).map((p, i) => (
                    <div key={`${p.topicId}-${p.difficultyLevel}-${i}`} style={{ display: 'flex', justifyContent: 'space-between', padding: '0.3rem 0', borderBottom: '1px solid var(--color-border)' }}>
                      <span>{p.topicTitle} ({p.difficultyLevel}) · Rev {p.completedRevision}</span>
                      <span className={`badge ${p.status === 'Completed' ? (p.completedOnCurrentRevision ? 'badge-success' : 'badge-peach') : 'badge-neutral'}`}>
                        {p.status}{p.status === 'Completed' && !p.completedOnCurrentRevision ? ' (Historical Rev)' : ''}
                      </span>
                    </div>
                  ))}
                </div>
              </div>
            ) : null}
          </div>
        ) : null}
      </Modal>

      <Modal
        open={Boolean(sectionTopic)}
        title={sectionTopic ? `Section Engagement: ${sectionTopic.title}` : 'Section Engagement'}
        onClose={() => setSectionTopic(null)}
      >
        {sectionLoading ? (
          <LoadingState label="Loading section engagement..." />
        ) : sectionRows.length === 0 ? (
          <p className="page-subtitle">No section-level engagement recorded for this topic in the selected date range.</p>
        ) : (
          <table className="admin-table">
            <thead>
              <tr><th>Difficulty</th><th>Section ID</th><th>Learners</th><th>Time</th><th>Completed</th></tr>
            </thead>
            <tbody>
              {sectionRows.map((r) => (
                <tr key={`${r.difficultyLevel}-${r.sectionId}`}>
                  <td>{r.difficultyLevel}</td>
                  <td><code>{r.sectionId}</code></td>
                  <td>{r.uniqueLearners}</td>
                  <td>{formatDuration(r.totalRecordedSeconds)}</td>
                  <td>{r.completedLearners}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Modal>
    </div>
  );
}

function RankingCard({
  title,
  items,
  format,
}: {
  title: string;
  items: AdminTopicAnalytics[];
  format: (item: AdminTopicAnalytics) => string;
}) {
  return (
    <div className="bento-card">
      <h3 style={{ marginTop: 0, fontSize: '0.96rem' }}>{title}</h3>
      {items.length === 0 ? (
        <p className="page-subtitle">Insufficient data</p>
      ) : (
        <ol style={{ margin: 0, paddingLeft: '1.25rem', display: 'flex', flexDirection: 'column', gap: '0.4rem', fontSize: '0.86rem' }}>
          {items.map((item) => (
            <li key={item.topicId} style={{ display: 'flex', justifyContent: 'space-between', gap: '0.5rem' }}>
              <span>{item.title}</span>
              <strong style={{ whiteSpace: 'nowrap' }}>{format(item)}</strong>
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}
