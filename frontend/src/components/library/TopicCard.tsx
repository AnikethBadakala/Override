import { Link } from 'react-router-dom';
import {
  Bookmark,
  CheckCircle2,
  ChevronDown,
  ChevronRight,
  Clock,
  Lock,
  Play,
} from 'lucide-react';
import type { CatalogTopic } from '../../types/catalog';

interface TopicCardProps {
  topic: CatalogTopic;
  bookmarked: boolean;
  onToggleBookmark: (topicId: string) => void;
  expanded: boolean;
  onToggleExpand: (topicId: string) => void;
  prerequisiteNames: string[];
}

export function TopicCard({
  topic,
  bookmarked,
  onToggleBookmark,
  expanded,
  onToggleExpand,
  prerequisiteNames,
}: TopicCardProps) {
  const isAvailable = topic.availability === 'Available';
  const progressClass =
    topic.progress === 'Completed'
      ? 'badge-success'
      : topic.progress === 'In Progress'
        ? 'badge-lavender'
        : 'badge-neutral';

  return (
    <article className="topic-card">
      <div className="topic-card-main">
        <div className="topic-card-left">
          <div className="topic-badges">
            <span className="topic-seq">{topic.sequence}</span>
            <span className={`badge ${isAvailable ? 'badge-success' : 'badge-neutral'}`}>
              {isAvailable ? 'Available' : 'Coming Soon'}
            </span>
            <span className={`badge ${progressClass}`}>
              {topic.progress === 'Completed' ? <CheckCircle2 size={12} /> : null}
              {topic.progress}
            </span>
            <span className="topic-id">{topic.nodeId}</span>
          </div>

          <h4>{topic.name}</h4>
          <p>{topic.description}</p>

          <div className="topic-meta-row">
            <span className="topic-meta-item">
              <Clock size={13} /> {topic.estimatedMinutes} min
            </span>
            <span className="topic-meta-item">
              Levels: {topic.difficulty.join(', ')}
            </span>
            {prerequisiteNames.length > 0 ? (
              <span className="topic-meta-item">
                <Lock size={13} /> Prereq: {prerequisiteNames.join(', ')}
              </span>
            ) : null}
          </div>
        </div>

        <div className="topic-card-actions">
          <button
            type="button"
            className={`btn btn-ghost btn-icon ${bookmarked ? 'bookmarked' : ''}`}
            onClick={() => onToggleBookmark(topic.nodeId)}
            aria-label={bookmarked ? `Remove bookmark for ${topic.name}` : `Bookmark ${topic.name}`}
            title={bookmarked ? 'Bookmarked' : 'Bookmark topic'}
          >
            <Bookmark size={17} fill={bookmarked ? 'currentColor' : 'none'} />
          </button>

          {isAvailable ? (
            <Link to={`/workspace/${topic.nodeId}`} className="btn btn-primary">
              <Play size={14} />
              {topic.progress === 'In Progress' ? 'Resume' : 'Start'}
            </Link>
          ) : (
            <button type="button" className="btn btn-secondary" disabled>
              Coming Soon
            </button>
          )}
        </div>
      </div>

      {topic.subtopics.length > 0 ? (
        <div className="topic-subtopics-wrap">
          <button
            type="button"
            className="subtopics-toggle"
            onClick={() => onToggleExpand(topic.nodeId)}
            aria-expanded={expanded}
          >
            {expanded ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
            <span>
              {topic.subtopics.length} subtopic{topic.subtopics.length === 1 ? '' : 's'}
            </span>
          </button>

          {expanded ? (
            <ul className="subtopics-list">
              {topic.subtopics.map((sub) => (
                <li key={sub.nodeId} className="subtopic-row">
                  <span className="subtopic-seq">{sub.sequence}</span>
                  <span className="subtopic-name">{sub.name}</span>
                  {sub.coveredByPilot ? (
                    <span className="badge badge-lavender">In pilot lesson</span>
                  ) : null}
                </li>
              ))}
            </ul>
          ) : null}
        </div>
      ) : null}
    </article>
  );
}
