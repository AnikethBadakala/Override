import { Link } from 'react-router-dom';
import {
  ArrowRight,
  Award,
  Flame,
  Play,
  Target,
  TrendingUp,
} from 'lucide-react';
import quotesData from '../../data/quotes.json';
import {
  ACTIVE_ROADMAPS,
  MOCK_USER_STATS,
  PENDING_REVISIONS,
  RECENT_ACTIVITY,
  WEEKLY_ACTIVITY,
} from '../../data/mockDashboard';
import type { QuoteItem } from '../../types';
import {
  ActivityChart,
  BentoCard,
  LearningTrackCard,
  MotivationalHero,
  ProgressBar,
  RevisionCard,
  StatCard,
} from '../../components/DashboardWidgets';
import '../../components/dashboard/dashboard.css';

const QUOTES = quotesData as QuoteItem[];

export function DashboardPage() {
  const xpIntoLevel = MOCK_USER_STATS.xp - MOCK_USER_STATS.xpForCurrentLevel;
  const xpSpan = MOCK_USER_STATS.xpForNextLevel - MOCK_USER_STATS.xpForCurrentLevel;
  const levelProgressPct = Math.round((xpIntoLevel / xpSpan) * 100);

  return (
    <div className="dashboard-page">
      <div className="bento-grid-main">
        <div className="span-8">
          <MotivationalHero quotes={QUOTES} />
        </div>

        <BentoCard className="span-4 weekly-card">
          <div className="bento-card-header">
            <h2>Weekly Activity</h2>
            <span className="badge badge-neutral">
              {MOCK_USER_STATS.weeklyMinutesTotal} min
            </span>
          </div>
          <ActivityChart data={WEEKLY_ACTIVITY} />
        </BentoCard>
      </div>

      <div className="stats-row">
        <StatCard
          label="Daily Streak"
          value={`${MOCK_USER_STATS.streakDays} days`}
          subtext="Keep showing up"
          icon={<Flame size={20} />}
          tone="coral"
        />
        <StatCard
          label={`Level ${MOCK_USER_STATS.level}`}
          value={`${MOCK_USER_STATS.xp.toLocaleString()} XP`}
          subtext={`${xpSpan - xpIntoLevel} XP to Level ${MOCK_USER_STATS.level + 1}`}
          icon={<Award size={20} />}
          tone="amber"
        />
        <StatCard
          label="Topics Mastered"
          value={MOCK_USER_STATS.topicsMastered}
          subtext={`${MOCK_USER_STATS.topicsInProgress} currently in progress`}
          icon={<Target size={20} />}
          tone="mint"
        />
        <StatCard
          label="Overall Progress"
          value={`${MOCK_USER_STATS.overallProgressPercent}%`}
          subtext={`${MOCK_USER_STATS.weeklyMinutesTotal} min this week`}
          icon={<TrendingUp size={20} />}
          tone="sky"
        />
      </div>

      <div className="bento-grid-main">
        <BentoCard className="span-7 continue-card" tone="peach">
          <div className="continue-top">
            <div>
              <span className="badge badge-lavender">Continue Learning</span>
              <h2>CAP Theorem</h2>
              <p className="continue-desc">
                Distributed systems and cloud · Beginner · Partition simulation ready
              </p>
            </div>
            <span className="badge badge-mint">Pilot</span>
          </div>

          <div className="continue-footer">
            <div className="continue-progress-wrap">
              <div className="progress-meta">
                <span>Section 3 of 9 (plus Assessment)</span>
                <span>33%</span>
              </div>
              <ProgressBar value={33} tone="peach" label="CAP Theorem lesson progress" />
            </div>

            <Link to="/workspace/OVR-4825AC2CCDC0A06E" className="btn btn-peach">
              <Play size={15} />
              Resume Lesson
            </Link>
          </div>
        </BentoCard>

        <BentoCard className="span-5">
          <div className="bento-card-header">
            <h2>Pending Revisions</h2>
            <Link to="/my-learning?tab=revisions" className="header-link">
              View queue <ArrowRight size={14} />
            </Link>
          </div>
          <div className="revision-list">
            {PENDING_REVISIONS.map((rev) => (
              <RevisionCard
                key={rev.id}
                topicId={rev.topicId}
                topicTitle={rev.topicTitle}
                sectionTitle={rev.sectionTitle}
                dueLabel={rev.dueLabel}
                urgency={rev.urgency}
              />
            ))}
          </div>
        </BentoCard>

        <BentoCard className="span-6">
          <div className="bento-card-header">
            <h2>Active Learning Tracks</h2>
            <Link to="/library" className="header-link">
              Browse Library <ArrowRight size={14} />
            </Link>
          </div>
          <div className="track-mini-list">
            {ACTIVE_ROADMAPS.map((track) => (
              <LearningTrackCard
                key={track.id}
                title={track.title}
                description={track.description}
                progressPercent={track.progressPercent}
                nextTopicId={track.nextTopicId}
                nextTopicTitle={track.nextTopicTitle}
                accent={track.accent}
              />
            ))}
          </div>
        </BentoCard>

        <BentoCard className="span-6">
          <div className="bento-card-header">
            <h2>Recent Learning Activity</h2>
            <span className="badge badge-neutral">Sample data</span>
          </div>
          <div className="recent-list">
            {RECENT_ACTIVITY.map((item) => (
              <div key={item.id} className="recent-item">
                <span className={`recent-dot ${item.type}`} aria-hidden="true" />
                <div className="recent-copy">
                  <strong>{item.title}</strong>
                  <span>{item.detail}</span>
                </div>
                <span className="recent-time">{item.time}</span>
              </div>
            ))}
          </div>

          <div className="level-inline">
            <div className="progress-meta">
              <span>Level {MOCK_USER_STATS.level} Progression</span>
              <span>
                {xpIntoLevel} / {xpSpan} XP
              </span>
            </div>
            <ProgressBar value={levelProgressPct} tone="lavender" size="sm" label="Level XP progress" />
          </div>
        </BentoCard>
      </div>
    </div>
  );
}
