import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, Clock } from 'lucide-react';
import type { QuoteItem } from '../types';
import { QuoteRotator } from './QuoteRotator';

export function BentoCard({
  className = '',
  children,
  tone = 'default',
}: {
  className?: string;
  children: ReactNode;
  tone?: 'default' | 'lavender' | 'peach' | 'mint' | 'sky' | 'amber';
}) {
  return <section className={`bento-card bento-${tone} ${className}`}>{children}</section>;
}

export function ProgressBar({
  value,
  label,
  tone = 'lavender',
  size = 'md',
}: {
  value: number;
  label?: string;
  tone?: 'lavender' | 'peach' | 'mint' | 'sky' | 'amber' | 'success';
  size?: 'sm' | 'md';
}) {
  const clamped = Math.max(0, Math.min(100, Math.round(value)));
  return (
    <div
      className={`progress-track progress-${size}`}
      role="progressbar"
      aria-valuenow={clamped}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-label={label ?? `${clamped}% complete`}
    >
      <div className={`progress-fill progress-fill-${tone}`} style={{ width: `${clamped}%` }} />
    </div>
  );
}

export function StatCard({
  label,
  value,
  subtext,
  icon,
  tone = 'lavender',
}: {
  label: string;
  value: string | number;
  subtext?: string;
  icon: ReactNode;
  tone?: 'lavender' | 'peach' | 'mint' | 'sky' | 'amber' | 'coral' | 'neutral';
}) {
  return (
    <div className={`bento-card stat-card stat-tile-${tone}`}>
      <div className={`stat-icon stat-icon-${tone}`} aria-hidden="true">
        {icon}
      </div>
      <div className="stat-content">
        <span className="stat-label">{label}</span>
        <strong className="stat-value">{value}</strong>
        {subtext ? <span className="stat-subtext">{subtext}</span> : null}
      </div>
    </div>
  );
}

export function LearningTrackCard({
  title,
  description,
  progressPercent,
  nextTopicId,
  nextTopicTitle,
  accent,
}: {
  title: string;
  description: string;
  progressPercent: number;
  nextTopicId: string;
  nextTopicTitle: string;
  accent: 'lavender' | 'peach';
}) {
  return (
    <div className={`track-mini track-mini-${accent}`}>
      <div className="track-mini-top">
        <div>
          <h4>{title}</h4>
          <p>{description}</p>
        </div>
        <span className="track-mini-pct">{progressPercent}%</span>
      </div>
      <ProgressBar value={progressPercent} tone={accent} size="sm" label={`${title} progress`} />
      <div className="track-mini-footer">
        <span className="track-mini-next">Next: {nextTopicTitle}</span>
        <Link to={`/workspace/${nextTopicId}`} className="track-mini-link">
          Open <ArrowRight size={14} />
        </Link>
      </div>
    </div>
  );
}

const BAR_TONES = ['tone-sky', 'tone-mint', 'tone-lavender'] as const;

export function ActivityChart({
  data,
}: {
  data: { day: string; minutes: number; xp: number }[];
}) {
  const maxMinutes = Math.max(...data.map((d) => d.minutes), 1);

  return (
    <div className="activity-chart" role="img" aria-label="Weekly learning minutes bar chart">
      {data.map((item, idx) => {
        const heightPct = Math.max(14, Math.round((item.minutes / maxMinutes) * 100));
        const isPeak = item.minutes === maxMinutes;
        const toneClass = isPeak ? 'peak' : BAR_TONES[idx % BAR_TONES.length];
        return (
          <div key={item.day} className="activity-bar-col">
            <span className="activity-bar-val">{item.minutes}m</span>
            <div className="activity-bar-track">
              <div
                className={`activity-bar-fill ${toneClass}`}
                style={{ height: `${heightPct}%` }}
                title={`${item.day}: ${item.minutes} min (${item.xp} XP)`}
              />
            </div>
            <span className="activity-bar-day">{item.day}</span>
          </div>
        );
      })}
    </div>
  );
}

export function RevisionCard({
  topicId,
  topicTitle,
  sectionTitle,
  dueLabel,
  urgency,
}: {
  topicId: string;
  topicTitle: string;
  sectionTitle: string;
  dueLabel: string;
  urgency: 'high' | 'medium' | 'low';
}) {
  const badgeClass =
    urgency === 'high' ? 'badge-coral' : urgency === 'medium' ? 'badge-amber' : 'badge-sky';

  return (
    <Link to={`/workspace/${topicId}`} className={`revision-item urgency-${urgency}`}>
      <div className="revision-info">
        <strong>{topicTitle}</strong>
        <span>{sectionTitle}</span>
      </div>
      <span className={`badge ${badgeClass}`}>
        <Clock size={12} />
        {dueLabel}
      </span>
    </Link>
  );
}

export function MotivationalHero({ quotes }: { quotes: QuoteItem[] }) {
  return (
    <section className="hero-card" aria-label="Motivational quote">
      <div className="hero-content">
        <span className="hero-eyebrow">YOUR NEXT VERSION</span>
        <QuoteRotator quotes={quotes} />
        <p className="hero-subtext">Stay hungry. Stay disciplined. Stay obsessed.</p>
      </div>

      <div className="hero-illustration" aria-hidden="true">
        <svg viewBox="0 0 240 200" fill="none" xmlns="http://www.w3.org/2000/svg">
          <circle cx="176" cy="52" r="24" fill="#FFB579" fillOpacity="0.95" />
          <circle cx="62" cy="48" r="7" fill="#6EE7B7" fillOpacity="0.85" />
          <circle cx="206" cy="96" r="5" fill="#93C5FD" fillOpacity="0.9" />
          <path d="M16 172L86 68L130 126L158 92L224 172H16Z" fill="#93C5FD" fillOpacity="0.32" />
          <path d="M44 172L108 82L152 142L180 108L228 172H44Z" fill="#FFFFFF" fillOpacity="0.34" />
          <path d="M108 82L122 102L108 98L96 105L108 82Z" fill="#FFF0DF" fillOpacity="0.95" />
          <path
            d="M108 82V46M108 46L134 55L108 64"
            stroke="#FFF0DF"
            strokeWidth="3.5"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
          <path d="M108 46L134 55L108 64V46Z" fill="#FFB579" />
          <path d="M22 172H222" stroke="#6EE7B7" strokeWidth="4" strokeLinecap="round" strokeOpacity="0.7" />
        </svg>
      </div>
    </section>
  );
}
