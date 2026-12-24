interface ActivityPoint {
  day: string;
  minutes: number;
  xp: number;
}

interface ActivityChartProps {
  data: ActivityPoint[];
}

const BAR_TONES = ['tone-sky', 'tone-mint', 'tone-lavender'] as const;

export function ActivityChart({ data }: ActivityChartProps) {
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
