import { Link } from 'react-router-dom';
import { Clock } from 'lucide-react';

interface RevisionCardProps {
  topicId: string;
  topicTitle: string;
  sectionTitle: string;
  dueLabel: string;
  urgency: 'high' | 'medium' | 'low';
}

export function RevisionCard({
  topicId,
  topicTitle,
  sectionTitle,
  dueLabel,
  urgency,
}: RevisionCardProps) {
  const badgeClass =
    urgency === 'high' ? 'badge-warning' : urgency === 'medium' ? 'badge-peach' : 'badge-neutral';

  return (
    <Link to={`/workspace/${topicId}`} className="revision-item">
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
