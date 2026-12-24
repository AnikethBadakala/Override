import { useMemo, useState } from 'react';
import { Layers } from 'lucide-react';
import {
  ALL_SAMPLE_TOPICS,
  CATALOG_STATS,
  MOCK_CATALOG_TRACKS,
} from '../../data/mockCatalog';
import { loadBookmarks, saveBookmarks } from '../../lib/storage';
import type { AvailabilityStatus, DifficultyLevel } from '../../types/catalog';
import { EmptyState } from '../../components/shared/EmptyState';
import { FilterControls } from '../../components/library/FilterControls';
import { SearchBar } from '../../components/library/SearchBar';
import { TopicTree } from '../../components/library/TopicTree';
import '../../components/library/library.css';

export function LibraryPage() {
  const [search, setSearch] = useState('');
  const [difficulty, setDifficulty] = useState<DifficultyLevel | 'all'>('all');
  const [availability, setAvailability] = useState<AvailabilityStatus | 'all'>('all');
  const [expandedTracks, setExpandedTracks] = useState<Set<string>>(
    () => new Set(['OVR-2D12851E904B8193']),
  );
  const [expandedModules, setExpandedModules] = useState<Set<string>>(
    () => new Set(['OVR-2843F55156D2A0AE']),
  );
  const [expandedTopics, setExpandedTopics] = useState<Set<string>>(new Set());
  const [bookmarkedIds, setBookmarkedIds] = useState<Set<string>>(
    () => new Set(loadBookmarks()),
  );

  const topicNameById = useMemo(
    () => new Map(ALL_SAMPLE_TOPICS.map((t) => [t.nodeId, t.name])),
    [],
  );

  const filteredTracks = useMemo(() => {
    const q = search.trim().toLowerCase();
    return MOCK_CATALOG_TRACKS.map((track) => {
      const modules = track.modules
        .map((mod) => {
          const topics = mod.topics.filter((topic) => {
            if (difficulty !== 'all' && !topic.difficulty.includes(difficulty)) return false;
            if (availability !== 'all' && topic.availability !== availability) return false;
            if (!q) return true;
            const hay = [
              track.name,
              mod.name,
              topic.name,
              topic.nodeId,
              topic.description,
              ...topic.subtopics.map((s) => s.name),
            ]
              .join(' ')
              .toLowerCase();
            return hay.includes(q);
          });
          return { ...mod, topics };
        })
        .filter((mod) => mod.topics.length > 0);

      const matchesTrackName =
        !q && difficulty === 'all' && availability === 'all'
          ? true
          : q
            ? track.name.toLowerCase().includes(q) || modules.length > 0
            : modules.length > 0;

      if (!matchesTrackName) return null;
      return { ...track, modules };
    }).filter((t): t is NonNullable<typeof t> => t !== null);
  }, [search, difficulty, availability]);

  const toggleSet = (setter: React.Dispatch<React.SetStateAction<Set<string>>>, id: string) => {
    setter((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const handleToggleBookmark = (topicId: string) => {
    setBookmarkedIds((prev) => {
      const next = new Set(prev);
      if (next.has(topicId)) next.delete(topicId);
      else next.add(topicId);
      saveBookmarks(Array.from(next));
      return next;
    });
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Library</h1>
          <p className="page-subtitle">
            Browse the V11 catalog hierarchy: Track &gt; Module &gt; Topic &gt; Subtopic.
          </p>
        </div>
        <span className="badge badge-peach">
          <Layers size={13} />
          {CATALOG_STATS.availableLessons} pilot lesson available
        </span>
      </header>

      <div className="catalog-banner">
        <strong>Master Catalog V11 (representative sample):</strong>
        <span>
          {CATALOG_STATS.tracks} Tracks · {CATALOG_STATS.modules} Modules ·{' '}
          {CATALOG_STATS.topics.toLocaleString()} Topics ·{' '}
          {CATALOG_STATS.subtopics.toLocaleString()} Subtopics.
        </span>
        <span className="badge badge-neutral">
          {CATALOG_STATS.sourceRecordsExcluded.toLocaleString()} source records hidden
        </span>
      </div>

      <div className="library-toolbar card-surface">
        <SearchBar value={search} onChange={setSearch} />
        <FilterControls
          difficulty={difficulty}
          onDifficultyChange={setDifficulty}
          availability={availability}
          onAvailabilityChange={setAvailability}
        />
      </div>

      {filteredTracks.length === 0 ? (
        <EmptyState
          title="No matching catalog entries"
          description="Try clearing your search or adjusting the difficulty and availability filters."
          action={
            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => {
                setSearch('');
                setDifficulty('all');
                setAvailability('all');
              }}
            >
              Reset filters
            </button>
          }
        />
      ) : (
        <TopicTree
          tracks={filteredTracks}
          expandedTracks={expandedTracks}
          expandedModules={expandedModules}
          expandedTopics={expandedTopics}
          bookmarkedIds={bookmarkedIds}
          onToggleTrack={(id) => toggleSet(setExpandedTracks, id)}
          onToggleModule={(id) => toggleSet(setExpandedModules, id)}
          onToggleTopic={(id) => toggleSet(setExpandedTopics, id)}
          onToggleBookmark={handleToggleBookmark}
          topicNameById={topicNameById}
        />
      )}
    </div>
  );
}
