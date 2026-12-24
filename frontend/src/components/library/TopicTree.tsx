import { ChevronDown, ChevronRight, FolderOpen } from 'lucide-react';
import type { CatalogTrack } from '../../types/catalog';
import { TopicCard } from './TopicCard';

interface TopicTreeProps {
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
}: TopicTreeProps) {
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
