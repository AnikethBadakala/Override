import type { DifficultyLevel } from '../../types/catalog';

const LEVEL_LABELS: Record<DifficultyLevel, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};

interface DifficultySelectorProps {
  levels: DifficultyLevel[];
  selected: DifficultyLevel;
  onSelect: (level: DifficultyLevel) => void;
}

export function DifficultySelector({
  levels,
  selected,
  onSelect,
}: DifficultySelectorProps) {
  return (
    <div className="difficulty-selector" role="tablist" aria-label="Lesson difficulty level">
      {levels.map((level) => {
        const active = level === selected;
        return (
          <button
            key={level}
            type="button"
            role="tab"
            aria-selected={active}
            className={`difficulty-tab ${active ? 'active' : ''}`}
            onClick={() => onSelect(level)}
          >
            {LEVEL_LABELS[level]}
          </button>
        );
      })}
    </div>
  );
}
