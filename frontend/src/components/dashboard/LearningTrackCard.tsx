import { Link } from 'react-router-dom';
import { ArrowRight } from 'lucide-react';
import { ProgressBar } from './ProgressBar';

interface LearningTrackCardProps {
  title: string;
  description: string;
  progressPercent: number;
  nextTopicId: string;
  nextTopicTitle: string;
  accent: 'lavender' | 'peach';
}

export function LearningTrackCard({
  title,
  description,
  progressPercent,
  nextTopicId,
  nextTopicTitle,
  accent,
}: LearningTrackCardProps) {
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
