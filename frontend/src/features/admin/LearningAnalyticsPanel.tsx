import { useCallback, useEffect, useState } from 'react';
import { BarChart3, ChevronLeft, ChevronRight, Clock, Info, RefreshCw, Search, Trophy, Users } from 'lucide-react';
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

function formatAxisDuration(seconds: number): string {
  if (seconds <= 0) return '0m';
  if (seconds >= 3600) return `${(seconds / 3600).toFixed(seconds % 3600 === 0 ? 0 : 1)}h`;
  if (seconds >= 60) return `${Math.round(seconds / 60)}m`;
  return `${seconds}s`;
}

function formatShortDate(isoDate: string): string {
  const parts = isoDate.split('-');
  if (parts.length !== 3) return isoDate;
  const monthNames = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  const m = Number(parts[1]) - 1;
  const d = Number(parts[2]);
  if (m >= 0 && m < 12 && !Number.isNaN(d)) {
    return `${monthNames[m]} ${d}`;
  }
  return isoDate;
}

const RANGE_LABELS: Record<'today' | '7d' | '30d' | 'all' | 'custom', string> = {
  today: 'Today',
  '7d': 'Last 7 days',
  '30d': 'Last 30 days',
  all: 'All time',
  custom: 'Custom range',
};

function pickAxisLabels<T extends { date: string }>(points: T[]): string[] {
  if (points.length === 0) return [];
  if (points.length <= 5) return points.map((p) => formatShortDate(p.date));
  const indices = [0, Math.floor((points.length - 1) / 3), Math.floor(((points.length - 1) * 2) / 3), points.length - 1];
  return Array.from(new Set(indices)).map((i) => formatShortDate(points[i].date));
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
  const rangeLabel = RANGE_LABELS[range];
  const xAxisLabels = overview ? pickAxisLabels(overview.dailyTrend) : [];
  const learnerTotalPages = learnersPage ? Math.max(1, Math.ceil(learnersPage.totalCount / learnersPage.pageSize)) : 1;
  const topicTotalPages = topicsPage ? Math.max(1, Math.ceil(topicsPage.totalCount / topicsPage.pageSize)) : 1;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
      <div className="bento-card analytics-toolbar">
        <div className="analytics-tabs" role="tablist" aria-label="Analytics sections">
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
              role="tab"
              aria-selected={subView === key}
              className={`analytics-tab ${subView === key ? 'active' : ''}`}
              onClick={() => setSubView(key)}
            >
              <Icon size={14} /> {label}
            </button>
          ))}
        </div>

        <div className="analytics-controls">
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
            className="btn btn-secondary"
            style={{ minHeight: 42 }}
            onClick={() => {
              if (subView === 'overview') void loadOverview();
              if (subView === 'learners') void loadLearners();
              if (subView === 'topics') void loadTopics();
              if (subView === 'rankings') void loadRankings();
            }}
          >
            <RefreshCw size={14} /> Refresh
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

            <div className="bento-card analytics-summary-strip">
              <div className="analytics-summary-tile"><span className="stat-label">Topics Started</span><div className="stat-value tabular-nums">{overview.topicsStarted}</div></div>
              <div className="analytics-summary-tile"><span className="stat-label">Levels Completed</span><div className="stat-value tabular-nums">{overview.topicsCompleted}</div></div>
              <div className="analytics-summary-tile"><span className="stat-label">Topics Mastered</span><div className="stat-value tabular-nums">{overview.topicsMastered}</div></div>
              <div className="analytics-summary-tile"><span className="stat-label">Sections Completed</span><div className="stat-value tabular-nums">{overview.sectionsCompleted}</div></div>
            </div>

            <div className="bento-grid-main">
              <div className="bento-card span-6">
                <div className="analytics-chart-header">
                  <h3>Daily Learning Time Trend</h3>
                  <span className="analytics-chart-range">{rangeLabel}</span>
                </div>
                {!overview.hasRecordedTimeData ? (
                  <p className="page-subtitle">No active engagement heartbeats recorded yet in this date range.</p>
                ) : (
                  <div className="analytics-chart-shell" role="img" aria-label={`Daily learning time trend for ${rangeLabel}`}>
                    <div className="analytics-chart-yaxis" aria-hidden="true">
                      <span>{formatAxisDuration(maxTrendSeconds)}</span>
                      <span>{formatAxisDuration(Math.round(maxTrendSeconds / 2))}</span>
                      <span>0m</span>
                    </div>
                    <div className="analytics-chart-plot">
                      {overview.dailyTrend.map((pt) => {
                        const pct = Math.max(pt.recordedSeconds > 0 ? 6 : 2, Math.round((pt.recordedSeconds / maxTrendSeconds) * 100));
                        return (
                          <div
                            key={pt.date}
                            className="analytics-bar-wrap"
                            tabIndex={0}
                            aria-label={`${formatShortDate(pt.date)}: ${formatDuration(pt.recordedSeconds)}`}
                          >
                            <div
                              className="analytics-bar"
                              style={{
                                height: `${pct}%`,
                                background: pt.recordedSeconds > 0 ? 'var(--color-lavender)' : 'var(--color-surface-subtle)',
                              }}
                            />
                            <span className="analytics-tooltip">
                              {formatShortDate(pt.date)} · {formatDuration(pt.recordedSeconds)}
                            </span>
                          </div>
                        );
                      })}
                    </div>
                    <div className="analytics-chart-xaxis" aria-hidden="true">
                      {xAxisLabels.map((lbl) => (
                        <span key={lbl}>{lbl}</span>
                      ))}
                    </div>
                  </div>
                )}
              </div>

              <div className="bento-card span-6">
                <div className="analytics-chart-header">
                  <h3>Active Learners Trend</h3>
                  <span className="analytics-chart-range">{rangeLabel}</span>
                </div>
                {overview.dailyTrend.every((d) => d.activeLearners === 0) ? (
                  <p className="page-subtitle">No active learner events in this date range.</p>
                ) : (
                  <div className="analytics-chart-shell" role="img" aria-label={`Active learners trend for ${rangeLabel}`}>
                    <div className="analytics-chart-yaxis" aria-hidden="true">
                      <span>{maxTrendActive}</span>
                      <span>{Math.round(maxTrendActive / 2)}</span>
                      <span>0</span>
                    </div>
                    <div className="analytics-chart-plot">
                      {overview.dailyTrend.map((pt) => {
                        const pct = Math.max(pt.activeLearners > 0 ? 8 : 2, Math.round((pt.activeLearners / maxTrendActive) * 100));
                        return (
                          <div
                            key={pt.date}
                            className="analytics-bar-wrap"
                            tabIndex={0}
                            aria-label={`${formatShortDate(pt.date)}: ${pt.activeLearners} active learners`}
                          >
                            <div
                              className="analytics-bar"
                              style={{
                                height: `${pct}%`,
                                background: pt.activeLearners > 0 ? 'var(--color-mint)' : 'var(--color-surface-subtle)',
                              }}
                            />
                            <span className="analytics-tooltip">
                              {formatShortDate(pt.date)} · {pt.activeLearners} active
                            </span>
                          </div>
                        );
                      })}
                    </div>
                    <div className="analytics-chart-xaxis" aria-hidden="true">
                      {xAxisLabels.map((lbl) => (
                        <span key={lbl}>{lbl}</span>
                      ))}
                    </div>
                  </div>
                )}
              </div>

              <div className="bento-card span-6">
                <div className="analytics-chart-header">
                  <h3>Engagement by Difficulty Level</h3>
                  <span className="analytics-chart-range">% of total</span>
                </div>
                <div className="analytics-diff-list">
                  {overview.difficultyDistribution.map((d) => {
                    const total = Math.max(1, overview.difficultyDistribution.reduce((s, x) => s + x.recordedSeconds, 0));
                    const pct = Math.round((d.recordedSeconds / total) * 100);
                    return (
                      <div key={d.difficultyLevel}>
                        <div className="analytics-diff-row">
                          <strong style={{ textTransform: 'capitalize' }}>{d.difficultyLevel}</strong>
                          <span className="tabular-nums" style={{ color: 'var(--color-text-secondary)' }}>
                            {formatDuration(d.recordedSeconds, overview.hasRecordedTimeData)} ({pct}%)
                          </span>
                        </div>
                        <div className="analytics-diff-track">
                          <div
                            className="analytics-diff-fill"
                            style={{
                              width: `${pct}%`,
                              background: d.difficultyLevel === 'advanced' ? 'var(--color-coral)' : d.difficultyLevel === 'intermediate' ? 'var(--color-amber)' : 'var(--color-mint)',
                            }}
                          />
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>

              <div className="bento-card span-6">
                <div className="analytics-chart-header">
                  <h3>Topic Completion Distribution</h3>
                </div>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(2, minmax(0, 1fr))', gap: '0.75rem' }}>
                  {overview.completionDistribution.map((c) => (
                    <div key={c.label} className="analytics-summary-tile">
                      <div className="stat-label">{c.label}</div>
                      <div className="tabular-nums" style={{ fontSize: '1.3rem', fontWeight: 800 }}>{c.count}</div>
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
        <div className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '0.95rem' }}>
          <div className="filter-toolbar">
            <div className="search-control">
              <Search size={15} className="search-control-icon" aria-hidden="true" />
              <input
                type="search"
                className="form-input"
                placeholder="Search learners..."
                aria-label="Search learners"
                value={learnerQ}
                onChange={(e) => { setLearnerQ(e.target.value); setLearnerPageNum(1); }}
              />
            </div>
            <select className="form-input" aria-label="Filter by role" value={learnerRole} onChange={(e) => { setLearnerRole(e.target.value); setLearnerPageNum(1); }}>
              <option value="">All Roles</option>
              <option value="Learner">Learner</option>
              <option value="Admin">Admin</option>
            </select>
            <select className="form-input" aria-label="Filter by status" value={learnerStatus} onChange={(e) => { setLearnerStatus(e.target.value); setLearnerPageNum(1); }}>
              <option value="">All Status</option>
              <option value="active">Active</option>
              <option value="inactive">Inactive</option>
            </select>
            <select className="form-input" aria-label="Sort learners" value={learnerSort} onChange={(e) => { setLearnerSort(e.target.value); setLearnerPageNum(1); }}>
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
            <>
              <div className="table-wrap">
                <table className="admin-table">
                  <thead>
                    <tr>
                      <th>Learner</th>
                      <th>Role</th>
                      <th>Status</th>
                      <th>Last Activity</th>
                      <th className="col-num">Time</th>
                      <th className="col-num">Streak</th>
                      <th className="col-num">XP / Lvl</th>
                      <th className="col-num">Mastered</th>
                      <th className="col-num">Pass Rate</th>
                      <th className="col-actions">Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {learnersPage.items.map((l) => (
                      <tr key={l.userId}>
                        <td><strong>{l.displayName}</strong></td>
                        <td><span className="badge badge-neutral">{l.role}</span></td>
                        <td><span className={`badge ${l.isActive ? 'badge-success' : 'badge-danger'}`}>{l.isActive ? 'Active' : 'Inactive'}</span></td>
                        <td style={{ whiteSpace: 'nowrap' }}>{l.lastLearningActivityUtc ? new Date(l.lastLearningActivityUtc).toLocaleDateString() : '—'}</td>
                        <td className="col-num">{formatDuration(l.totalRecordedSeconds, l.hasRecordedTime)}</td>
                        <td className="col-num">{l.currentStreak}d</td>
                        <td className="col-num">{l.totalXp.toLocaleString()} (L{l.level})</td>
                        <td className="col-num">{l.topicsMastered}</td>
                        <td className="col-num">{l.assessmentAttempts > 0 ? `${l.assessmentPassRate}% (${l.assessmentAttempts})` : '—'}</td>
                        <td className="col-actions">
                          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openLearnerDetail(l)}>
                            Details
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {learnerTotalPages > 1 ? (
                <div className="analytics-pagination">
                  <span>{learnersPage.totalCount} learners</span>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                    <button type="button" className="btn btn-secondary btn-sm" disabled={learnerPageNum <= 1} onClick={() => setLearnerPageNum((p) => Math.max(1, p - 1))}>
                      <ChevronLeft size={14} /> Prev
                    </button>
                    <span className="tabular-nums">Page {learnerPageNum} of {learnerTotalPages}</span>
                    <button type="button" className="btn btn-secondary btn-sm" disabled={learnerPageNum >= learnerTotalPages} onClick={() => setLearnerPageNum((p) => Math.min(learnerTotalPages, p + 1))}>
                      Next <ChevronRight size={14} />
                    </button>
                  </div>
                </div>
              ) : null}
            </>
          )}
        </div>
      ) : null}

      {subView === 'topics' ? (
        <div className="bento-card" style={{ display: 'flex', flexDirection: 'column', gap: '0.95rem' }}>
          <div className="filter-toolbar">
            <div className="search-control">
              <Search size={15} className="search-control-icon" aria-hidden="true" />
              <input
                type="search"
                className="form-input"
                placeholder="Search topics..."
                aria-label="Search topics"
                value={topicQ}
                onChange={(e) => { setTopicQ(e.target.value); setTopicPageNum(1); }}
              />
            </div>
            <select className="form-input" aria-label="Sort topics" value={topicSort} onChange={(e) => { setTopicSort(e.target.value); setTopicPageNum(1); }}>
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
            <>
              <div className="table-wrap">
                <table className="admin-table">
                  <thead>
                    <tr>
                      <th>Topic</th>
                      <th className="col-num">Learners</th>
                      <th className="col-num">Started</th>
                      <th className="col-num">Completed</th>
                      <th className="col-num">Mastered</th>
                      <th className="col-num">Time</th>
                      <th className="col-num">Bookmarks</th>
                      <th className="col-num">Pass / Fail</th>
                      <th className="col-actions">Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {topicsPage.items.map((t) => (
                      <tr key={t.topicId}>
                        <td style={{ minWidth: 220 }}>
                          <strong>{t.title}</strong>
                          <div className="stat-subtext">{t.categoryName ?? ''}{t.collectionName ? ` · ${t.collectionName}` : ''}</div>
                        </td>
                        <td className="col-num">{t.uniqueLearners}</td>
                        <td className="col-num">{t.learnersStarted}</td>
                        <td className="col-num">{t.learnersCompleted} ({t.completionRate}%)</td>
                        <td className="col-num">{t.learnersMastered}</td>
                        <td className="col-num">{formatDuration(t.totalRecordedSeconds, t.totalRecordedSeconds > 0)}</td>
                        <td className="col-num">{t.bookmarkCount}</td>
                        <td className="col-num">{t.assessmentAttempts > 0 ? `${t.assessmentPassRate}% / ${t.assessmentFailureRate}%` : '—'}</td>
                        <td className="col-actions">
                          <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openSectionBreakdown(t)}>
                            Sections
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {topicTotalPages > 1 ? (
                <div className="analytics-pagination">
                  <span>{topicsPage.totalCount} topics</span>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem' }}>
                    <button type="button" className="btn btn-secondary btn-sm" disabled={topicPageNum <= 1} onClick={() => setTopicPageNum((p) => Math.max(1, p - 1))}>
                      <ChevronLeft size={14} /> Prev
                    </button>
                    <span className="tabular-nums">Page {topicPageNum} of {topicTotalPages}</span>
                    <button type="button" className="btn btn-secondary btn-sm" disabled={topicPageNum >= topicTotalPages} onClick={() => setTopicPageNum((p) => Math.min(topicTotalPages, p + 1))}>
                      Next <ChevronRight size={14} />
                    </button>
                  </div>
                </div>
              ) : null}
            </>
          )}
        </div>
      ) : null}

      {subView === 'rankings' ? (
        rankingsLoading ? (
          <LoadingState label="Loading topic rankings..." />
        ) : !rankings ? (
          <EmptyState title="No rankings available" description="Data will populate as learners engage with topics." />
        ) : (
          <div className="analytics-rankings-grid">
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
          <div className="table-wrap">
            <table className="admin-table">
              <thead>
                <tr>
                  <th>Difficulty</th>
                  <th>Section ID</th>
                  <th className="col-num">Learners</th>
                  <th className="col-num">Time</th>
                  <th className="col-num">Completed</th>
                </tr>
              </thead>
              <tbody>
                {sectionRows.map((r) => (
                  <tr key={`${r.difficultyLevel}-${r.sectionId}`}>
                    <td style={{ textTransform: 'capitalize' }}>{r.difficultyLevel}</td>
                    <td><code>{r.sectionId}</code></td>
                    <td className="col-num">{r.uniqueLearners}</td>
                    <td className="col-num">{formatDuration(r.totalRecordedSeconds)}</td>
                    <td className="col-num">{r.completedLearners}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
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
    <div className="bento-card analytics-ranking-card">
      <h3>{title}</h3>
      {items.length === 0 ? (
        <p className="page-subtitle">Insufficient data</p>
      ) : (
        <ol className="analytics-ranking-list">
          {items.map((item, idx) => (
            <li key={item.topicId} className="analytics-ranking-item">
              <span className="analytics-rank-num" aria-hidden="true">{idx + 1}</span>
              <span className="analytics-rank-title" title={item.title}>{item.title}</span>
              <span className="analytics-rank-value">{format(item)}</span>
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}
