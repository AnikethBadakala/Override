import { Link } from 'react-router-dom';
import {
  Bookmark,
  CheckCircle2,
  ChevronDown,
  ChevronRight,
  Clock,
  FolderOpen,
  Lock,
  Play,
  Search,
  X,
} from 'lucide-react';
import type {
  AvailabilityStatus,
  CatalogTopic,
  CatalogTrack,
  DifficultyLevel,
} from '../types';

export function SearchBar({
  value,
  onChange,
  placeholder = 'Search tracks, modules, topics, or subtopics...',
}: {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
}) {
  return (
    <div className="search-bar">
      <Search size={17} className="search-icon" aria-hidden="true" />
      <input
        type="search"
        className="input-field search-input"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        aria-label="Search learning catalog"
      />
      {value ? (
        <button
          type="button"
          className="search-clear"
          onClick={() => onChange('')}
          aria-label="Clear search"
        >
          <X size={15} />
        </button>
      ) : null}
    </div>
  );
}

export function FilterControls({
  difficulty,
  onDifficultyChange,
  availability,
  onAvailabilityChange,
}: {
  difficulty: DifficultyLevel | 'all';
  onDifficultyChange: (value: DifficultyLevel | 'all') => void;
  availability: AvailabilityStatus | 'all';
  onAvailabilityChange: (value: AvailabilityStatus | 'all') => void;
}) {
  return (
    <div className="filter-controls">
      <label className="filter-group">
        <span className="filter-label">Difficulty</span>
        <select
          className="input-field filter-select"
          value={difficulty}
          onChange={(e) => onDifficultyChange(e.target.value as DifficultyLevel | 'all')}
        >
          <option value="all">All levels</option>
          <option value="beginner">Beginner</option>
          <option value="intermediate">Intermediate</option>
          <option value="advanced">Advanced</option>
        </select>
      </label>

      <label className="filter-group">
        <span className="filter-label">Availability</span>
        <select
          className="input-field filter-select"
          value={availability}
          onChange={(e) => onAvailabilityChange(e.target.value as AvailabilityStatus | 'all')}
        >
          <option value="all">All statuses</option>
          <option value="Available">Available</option>
          <option value="Coming Soon">Coming Soon</option>
        </select>
      </label>
    </div>
  );
}

function TopicCard({
  topic,
  bookmarked,
  onToggleBookmark,
  expanded,
  onToggleExpand,
  prerequisiteNames,
}: {
  topic: CatalogTopic;
  bookmarked: boolean;
  onToggleBookmark: (topicId: string) => void;
  expanded: boolean;
  onToggleExpand: (topicId: string) => void;
  prerequisiteNames: string[];
}) {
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
            <span className="topic-meta-item">Levels: {topic.difficulty.join(', ')}</span>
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

export function TopicTree({
  tracks,
  expandedTracks,
  expandedModules,
  expandedTopics,
  bookmarkedIds,
  onToggleTrack,
  onToggleModule,
  onToggleTopic,
  onToggleBookmark,
  topicNameById,
}: {
  tracks: CatalogTrack[];
  expandedTracks: Set<string>;
  expandedModules: Set<string>;
  expandedTopics: Set<string>;
  bookmarkedIds: Set<string>;
  onToggleTrack: (trackId: string) => void;
  onToggleModule: (moduleId: string) => void;
  onToggleTopic: (topicId: string) => void;
  onToggleBookmark: (topicId: string) => void;
  topicNameById: Map<string, string>;
}) {
  return (
    <div className="topic-tree">
      {tracks.map((track) => {
        const isTrackOpen = expandedTracks.has(track.nodeId);
        return (
          <section key={track.nodeId} className="tree-track card-surface">
            <button
              type="button"
              className="tree-track-header"
              onClick={() => onToggleTrack(track.nodeId)}
              aria-expanded={isTrackOpen}
            >
              <div className="tree-track-title">
                <span className={`track-seq-badge seq-${track.accent}`}>{track.sequence}</span>
                <div>
                  <h3>{track.name}</h3>
                  <p>{track.description}</p>
                </div>
              </div>
              <div className="tree-track-right">
                <span className="badge badge-neutral">
                  {track.modules.length > 0
                    ? `${track.modules.length} sample module${track.modules.length === 1 ? '' : 's'}`
                    : 'Deferred to API'}
                </span>
                {isTrackOpen ? <ChevronDown size={18} /> : <ChevronRight size={18} />}
              </div>
            </button>

            {isTrackOpen ? (
              <div className="tree-track-body">
                {track.modules.length === 0 ? (
                  <p className="tree-empty-note">
                    Representative topics for this track are deferred to Phase 3 database import.
                    Catalog Track ID preserved: <code>{track.nodeId}</code>
                  </p>
                ) : (
                  track.modules.map((mod) => {
                    const isModOpen = expandedModules.has(mod.nodeId);
                    return (
                      <div key={mod.nodeId} className="tree-module">
                        <button
                          type="button"
                          className="tree-module-header"
                          onClick={() => onToggleModule(mod.nodeId)}
                          aria-expanded={isModOpen}
                        >
                          <FolderOpen size={16} className="tree-module-icon" />
                          <span className="tree-module-seq">{mod.sequence}</span>
                          <strong>{mod.name}</strong>
                          <span className="tree-module-count">
                            {mod.topics.length} topic{mod.topics.length === 1 ? '' : 's'}
                          </span>
                          {isModOpen ? <ChevronDown size={16} /> : <ChevronRight size={16} />}
                        </button>

                        {isModOpen ? (
                          <div className="tree-module-body">
                            {mod.topics.map((topic) => (
                              <TopicCard
                                key={topic.nodeId}
                                topic={topic}
                                bookmarked={bookmarkedIds.has(topic.nodeId)}
                                onToggleBookmark={onToggleBookmark}
                                expanded={expandedTopics.has(topic.nodeId)}
                                onToggleExpand={onToggleTopic}
                                prerequisiteNames={topic.prerequisiteIds.map(
                                  (id) => topicNameById.get(id) ?? id,
                                )}
                              />
                            ))}
                          </div>
                        ) : null}
                      </div>
                    );
                  })
                )}
              </div>
            ) : null}
          </section>
        );
      })}
    </div>
  );
}
