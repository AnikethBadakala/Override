interface ProgressBarProps {
  value: number;
  label?: string;
  tone?: 'lavender' | 'peach' | 'mint' | 'sky' | 'amber' | 'success';
  size?: 'sm' | 'md';
}

export function ProgressBar({
  value,
  label,
  tone = 'lavender',
  size = 'md',
}: ProgressBarProps) {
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
