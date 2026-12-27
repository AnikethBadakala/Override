import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ArrowRight,
  Award,
  CheckCircle2,
  Flame,
  Play,
  Target,
  TrendingUp,
} from 'lucide-react';
import quotesData from '../../data/quotes.json';
import { fetchLearningDashboard } from '../../lib/api';
import type { DashboardSummary, QuoteItem } from '../../types';
import {
  ActivityChart,
  BentoCard,
  LearningTrackCard,
  MotivationalHero,
  ProgressBar,
  RevisionCard,
  StatCard,
} from '../../components/DashboardWidgets';
import { EmptyState } from '../../components/SharedUI';
import { GlobalSearchBar } from '../../components/GlobalSearchBar';
import '../../components/dashboard/dashboard.css';

const QUOTES = quotesData as QuoteItem[];

export function DashboardPage() {
  const [dashboard, setDashboard] = useState<DashboardSummary | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();
    fetchLearningDashboard(controller.signal)
      .then((dashRes) => setDashboard(dashRes))
      .catch(() => setDashboard(null))
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, []);

  const hasWeeklyMinutes = Boolean(
    dashboard?.weeklyActivity.some((d) => d.minutes > 0 || d.count > 0),
  );

  return (
    <div className="dashboard-page">
      <GlobalSearchBar />

      <div className="bento-grid-main">
        <div className="span-8">
          <MotivationalHero quotes={QUOTES} />
        </div>

        <BentoCard className="span-4 weekly-card">
          <div className="bento-card-header">
            <h2>Weekly Activity</h2>
            <span className="badge badge-lavender">
              {dashboard
                ? `${dashboard.weeklyActivity.reduce((s, d) => s + d.minutes, 0)}m`
                : 'Live'}
            </span>
          </div>
          {loading ? (
            <p className="page-subtitle">Loading activity...</p>
          ) : hasWeeklyMinutes && dashboard ? (
            <ActivityChart
              data={dashboard.weeklyActivity.map((d) => ({
                day: d.day,
                minutes: d.minutes,
                xp: d.count * 10,
              }))}
            />
          ) : (
            <EmptyState
              title="No activity this week"
              description="Complete a lesson section, assessment, or revision to record daily learning activity."
            />
          )}
        </BentoCard>
      </div>

      <div className="stats-row">
        <StatCard
          label="Experience (XP)"
          value={loading ? '—' : dashboard ? dashboard.totalXp.toLocaleString() : '0'}
          subtext={
            dashboard
              ? `Level ${dashboard.level} · ${dashboard.currentLevelXp}/${dashboard.nextLevelXp} XP`
              : 'Start earning XP'
          }
          icon={<Award size={20} />}
          tone="amber"
        />
        <StatCard
          label="Daily Streak"
          value={loading ? '—' : dashboard ? `${dashboard.currentStreak}d` : '0d'}
          subtext={
            dashboard
              ? `Best: ${dashboard.longestStreak} day${dashboard.longestStreak === 1 ? '' : 's'}`
              : 'Consecutive active days'
          }
          icon={<Flame size={20} />}
          tone="coral"
        />
        <StatCard
          label="Topics Mastered"
          value={loading ? '—' : dashboard ? dashboard.topicsMastered.toLocaleString() : '0'}
          subtext={
            dashboard
              ? `of ${dashboard.totalPublishedLessons} published topic${dashboard.totalPublishedLessons === 1 ? '' : 's'}${dashboard.topicsInProgress ? ` · ${dashboard.topicsInProgress} in progress` : ''}`
              : 'All difficulty levels passed'
          }
          icon={<CheckCircle2 size={20} />}
          tone="mint"
        />
        <StatCard
          label="Overall Progress"
          value={loading ? '—' : dashboard ? `${dashboard.overallProgressPercent}%` : '0%'}
          subtext={
            dashboard
              ? `${dashboard.activeCategories ?? 0} categor${(dashboard.activeCategories ?? 0) === 1 ? 'y' : 'ies'} · ${dashboard.activeTopics ?? dashboard.totalPublishedLessons} active topic${(dashboard.activeTopics ?? dashboard.totalPublishedLessons) === 1 ? '' : 's'}`
              : 'Active library progress'
          }
          icon={<TrendingUp size={20} />}
          tone="sky"
        />
      </div>

      <div className="bento-grid-main">
        <BentoCard className="span-7 continue-card" tone="peach">
          {dashboard?.continueLearning ? (
            (() => {
              const cont = dashboard.continueLearning;
              const isContUniversal = Boolean(cont.isUniversal || !cont.difficultyLevel);
              const totalSecs = cont.totalSections ?? 0;
              const doneSecs = cont.completedSections ?? 0;
              const topicPct = totalSecs > 0 ? (cont.progressPercent ?? Math.round((doneSecs / totalSecs) * 100)) : 0;
              const params = new URLSearchParams();
              if (!isContUniversal && cont.difficultyLevel) {
                params.set('level', cont.difficultyLevel);
              }
              if (cont.lastSectionId && cont.lastSectionId !== '__assessment__') {
                params.set('section', cont.lastSectionId);
              }
              const resumeUrl = `/workspace/${encodeURIComponent(cont.topicId)}${params.toString() ? `?${params.toString()}` : ''}`;

              return (
                <>
                  <div className="continue-top">
                    <div>
                      <span className="badge badge-lavender">Continue Learning</span>
                      <h2>{cont.topicTitle}</h2>
                      <p className="continue-desc">
                        {cont.trackName
                          ? `${cont.trackName}${cont.moduleName ? ` · ${cont.moduleName}` : ''}`
                          : 'Resume where you left off.'}
                        {!isContUniversal && cont.difficultyLevel ? ` (${cont.difficultyLevel})` : ''}
                      </p>
                    </div>
                    <span className={`badge ${cont.isMastered ? 'badge-success' : 'badge-mint'}`}>
                      {cont.isMastered ? 'Completed' : totalSecs > 0 ? `${doneSecs}/${totalSecs} Sections` : 'In Progress'}
                    </span>
                  </div>

                  {totalSecs > 0 ? (
                    <div style={{ margin: '0.75rem 0' }}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.82rem', marginBottom: '0.3rem' }}>
                        <span>
                          Topic Progress ({doneSecs} of {totalSecs} section{totalSecs === 1 ? '' : 's'})
                        </span>
                        <span className="tabular-nums">{topicPct}%</span>
                      </div>
                      <ProgressBar value={topicPct} tone="peach" size="sm" label="Topic completion progress" />
                    </div>
                  ) : null}

                  <div className="continue-footer">
                    <span className="stat-subtext">
                      Resume your last saved section.
                    </span>
                    <Link to={resumeUrl} className="btn btn-peach">
                      <Play size={15} />
                      Resume Lesson
                    </Link>
                  </div>
                </>
              );
            })()
          ) : (
            <>
              <div className="continue-top">
                <div>
                  <span className="badge badge-lavender">Knowledge Library</span>
                  <h2>Start Your Next Lesson</h2>
                  <p className="continue-desc">
                    {dashboard && dashboard.totalPublishedLessons > 0
                      ? `${dashboard.totalPublishedLessons} published topic${dashboard.totalPublishedLessons === 1 ? ' is' : 's are'} ready in your Knowledge Library.`
                      : 'Published independent topics will appear here as soon as an administrator publishes them.'}
                  </p>
                </div>
                <span className="badge badge-mint">
                  {dashboard ? `${dashboard.totalPublishedLessons} Ready` : 'Live'}
                </span>
              </div>

              <div className="continue-footer">
                <span className="stat-subtext">
                  {dashboard
                    ? `Level ${dashboard.level} · ${dashboard.currentLevelXp}/${dashboard.nextLevelXp} XP to next level`
                    : 'Track progress across every difficulty.'}
                </span>
                <Link to="/library" className="btn btn-peach">
                  <Target size={15} />
                  Browse Library
                </Link>
              </div>
            </>
          )}
        </BentoCard>

        <BentoCard className="span-5">
          <div className="bento-card-header">
            <h2>Pending Revisions</h2>
            <Link to="/my-learning?tab=revisions" className="header-link">
              {dashboard && dashboard.pendingRevisionCount > 0
                ? `${dashboard.pendingRevisionCount} Due`
                : 'Queue'} <ArrowRight size={14} />
            </Link>
          </div>
          {loading ? (
            <p className="page-subtitle">Loading revisions...</p>
          ) : !dashboard || dashboard.pendingRevisions.length === 0 ? (
            <EmptyState
              title="No revisions due"
              description="Pass a lesson assessment to automatically schedule spaced repetition reviews."
            />
          ) : (
            <div className="revision-list">
              {dashboard.pendingRevisions.map((rev) => (
                <RevisionCard
                  key={rev.id}
                  topicId={rev.topicId}
                  topicTitle={rev.topicTitle}
                  sectionTitle={`${rev.difficultyLevel ? `${rev.difficultyLevel} · ` : ''}Rev ${rev.lessonRevision}`}
                  dueLabel={rev.status === 'overdue' ? 'Overdue' : 'Due Today'}
                  urgency={rev.status === 'overdue' ? 'high' : 'medium'}
                />
              ))}
            </div>
          )}
        </BentoCard>

        <BentoCard className="span-7">
          <div className="bento-card-header">
            <h2>Active Roadmaps</h2>
            <Link to="/my-learning?tab=roadmaps" className="header-link">
              Manage Roadmaps <ArrowRight size={14} />
            </Link>
          </div>
          {loading ? (
            <p className="page-subtitle">Loading roadmaps...</p>
          ) : !dashboard || dashboard.activeRoadmaps.length === 0 ? (
            <EmptyState
              title="No active roadmaps yet"
              description="Enroll in one or more catalog tracks in My Learning to track ordered progress."
              action={
                <Link to="/my-learning?tab=roadmaps" className="btn btn-secondary">
                  Explore Roadmaps
                </Link>
              }
            />
          ) : (
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(260px, 1fr))', gap: '0.75rem' }}>
              {dashboard.activeRoadmaps.slice(0, 4).map((rm, idx) => (
                <LearningTrackCard
                  key={rm.id}
                  title={rm.title}
                  description={`${rm.completedTopics}/${rm.availableTopics} available mastered (${rm.totalTopics} total)`}
                  progressPercent={rm.progressPercent}
                  nextTopicId={rm.nextTopicId ?? ''}
                  nextTopicTitle={rm.nextTopicTitle ?? 'No available lessons yet'}
                  accent={idx % 2 === 0 ? 'lavender' : 'peach'}
                />
              ))}
            </div>
          )}
        </BentoCard>

        <BentoCard className="span-5">
          <div className="bento-card-header">
            <h2>Recent Activity</h2>
            <Link to="/my-learning?tab=progress" className="header-link">
              View All <ArrowRight size={14} />
            </Link>
          </div>
          {loading ? (
            <p className="page-subtitle">Loading recent activity...</p>
          ) : !dashboard || dashboard.recentActivity.length === 0 ? (
            <EmptyState
              title="No recent activity"
              description="Your completed sections, assessments, and revisions will appear here."
            />
          ) : (
            <div className="revision-list">
              {dashboard.recentActivity.slice(0, 6).map((act) => (
                <div key={act.id} className="revision-item">
                  <div className="revision-info">
                    <strong>{act.label}</strong>
                    <span>{new Date(act.occurredAtUtc).toLocaleString()}</span>
                  </div>
                  <span className="badge badge-neutral">Activity</span>
                </div>
              ))}
            </div>
          )}
        </BentoCard>
      </div>
    </div>
  );
}
