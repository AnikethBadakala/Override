import type { ReactNode } from 'react';

interface StatCardProps {
  label: string;
  value: string | number;
  subtext?: string;
  icon: ReactNode;
  tone?: 'lavender' | 'peach' | 'mint' | 'sky' | 'amber' | 'coral' | 'neutral';
}

export function StatCard({ label, value, subtext, icon, tone = 'lavender' }: StatCardProps) {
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
