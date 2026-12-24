import type { AvailabilityStatus, DifficultyLevel } from '../../types/catalog';

interface FilterControlsProps {
  difficulty: DifficultyLevel | 'all';
  onDifficultyChange: (value: DifficultyLevel | 'all') => void;
  availability: AvailabilityStatus | 'all';
  onAvailabilityChange: (value: AvailabilityStatus | 'all') => void;
}

export function FilterControls({
  difficulty,
  onDifficultyChange,
  availability,
  onAvailabilityChange,
}: FilterControlsProps) {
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
