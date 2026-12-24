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
import type { QuoteItem } from '../../types/quote';
import { ActivityChart } from '../../components/dashboard/ActivityChart';
import { BentoCard } from '../../components/dashboard/BentoCard';
import { LearningTrackCard } from '../../components/dashboard/LearningTrackCard';
import { MotivationalHero } from '../../components/dashboard/MotivationalHero';
import { ProgressBar } from '../../components/dashboard/ProgressBar';
import { RevisionCard } from '../../components/dashboard/RevisionCard';
import { StatCard } from '../../components/dashboard/StatCard';
import '../../components/dashboard/dashboard.css';

const QUOTES = quotesData as QuoteItem[];

export function DashboardPage() {
  const xpIntoLevel = MOCK_USER_STATS.xp - MOCK_USER_STATS.xpForCurrentLevel;
  const xpSpan = MOCK_USER_STATS.xpForNextLevel - MOCK_USER_STATS.xpForCurrentLevel;
  const levelProgressPct = Math.round((xpIntoLevel / xpSpan) * 100);

  return (
    <div className="dashboard-page">
      <MotivationalHero quotes={QUOTES} />

      <div className="stats-row">
        <StatCard
          label="Daily Streak"
          value={`${MOCK_USER_STATS.streakDays} days`}
          subtext="Keep showing up"
          icon={<Flame size={20} />}
          tone="peach"
        />
        <StatCard
          label={`Level ${MOCK_USER_STATS.level}`}
          value={`${MOCK_USER_STATS.xp.toLocaleString()} XP`}
          subtext={`${xpSpan - xpIntoLevel} XP to Level ${MOCK_USER_STATS.level + 1}`}
          icon={<Award size={20} />}
          tone="lavender"
        />
        <StatCard
          label="Topics Mastered"
          value={MOCK_USER_STATS.topicsMastered}
          subtext={`${MOCK_USER_STATS.topicsInProgress} currently in progress`}
          icon={<Target size={20} />}
          tone="lavender"
        />
        <StatCard
          label="Overall Progress"
          value={`${MOCK_USER_STATS.overallProgressPercent}%`}
          subtext={`${MOCK_USER_STATS.weeklyMinutesTotal} min this week`}
          icon={<TrendingUp size={20} />}
          tone="peach"
        />
      </div>

      <div className="bento-grid-main">
        <BentoCard className="span-7 continue-card" tone="peach">
          <div>
            <div className="continue-top">
              <div>
                <span className="badge badge-lavender">Continue Learning</span>
                <h2>CAP Theorem</h2>
                <p className="continue-desc">
                  Distributed systems and cloud · Beginner · Interactive partition simulation ready
                </p>
              </div>
              <span className="badge badge-neutral">Pilot Lesson</span>
            </div>
          </div>

          <div className="continue-footer">
            <div className="continue-progress-wrap">
              <div className="progress-meta">
                <span>Section 3 of 9 (plus Assessment)</span>
                <span>33%</span>
              </div>
              <ProgressBar value={33} tone="lavender" label="CAP Theorem lesson progress" />
            </div>

            <Link to="/workspace/OVR-4825AC2CCDC0A06E" className="btn btn-primary">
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
            <h2>Weekly Learning Activity</h2>
            <span className="badge badge-neutral">
              {MOCK_USER_STATS.weeklyMinutesTotal} min total · mock
            </span>
          </div>
          <ActivityChart data={WEEKLY_ACTIVITY} />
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

        <BentoCard className="span-7">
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
        </BentoCard>

        <BentoCard className="span-5" tone="lavender">
          <div className="bento-card-header">
            <h2>Level Progression</h2>
            <span className="badge badge-peach">Lv. {MOCK_USER_STATS.level}</span>
          </div>
          <p className="continue-desc" style={{ marginBottom: '0.9rem' }}>
            {xpIntoLevel} / {xpSpan} XP toward Level {MOCK_USER_STATS.level + 1}. Keep your streak
            alive by finishing one section or revision today.
          </p>
          <ProgressBar value={levelProgressPct} tone="peach" label="Level XP progress" />
          <div className="continue-footer" style={{ marginTop: '1rem' }}>
            <span className="stat-subtext">Mock progress until Phase 3 backend persistence</span>
            <Link to="/my-learning" className="header-link">
              My Learning <ArrowRight size={14} />
            </Link>
          </div>
        </BentoCard>
      </div>
    </div>
  );
}
