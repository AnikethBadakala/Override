import { useState } from 'react';
import { ChevronDown, ChevronRight, Lightbulb, Wrench } from 'lucide-react';
import type { ExerciseBlockData } from '../../types/lesson';

interface ExerciseCardProps {
  block: ExerciseBlockData;
}

export function ExerciseCard({ block }: ExerciseCardProps) {
  const [showHints, setShowHints] = useState(false);
  const [showSolution, setShowSolution] = useState(false);

  return (
    <div className="exercise-card">
      <div className="exercise-header">
        <span className="badge badge-peach">
          <Wrench size={12} />
          Exercise
        </span>
      </div>

      <p className="exercise-scenario">{block.scenario}</p>

      <div className="exercise-reqs">
        <strong>Requirements</strong>
        <ul>
          {block.requirements.map((req) => (
            <li key={req}>{req}</li>
          ))}
        </ul>
      </div>

      <div className="exercise-toggles">
        {block.hints.length > 0 ? (
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => setShowHints((v) => !v)}
            aria-expanded={showHints}
          >
            {showHints ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
            <Lightbulb size={14} />
            {showHints ? 'Hide hints' : `Show hints (${block.hints.length})`}
          </button>
        ) : null}

        <button
          type="button"
          className="btn btn-secondary"
          onClick={() => setShowSolution((v) => !v)}
          aria-expanded={showSolution}
        >
          {showSolution ? <ChevronDown size={15} /> : <ChevronRight size={15} />}
          {showSolution ? 'Hide solution' : 'Reveal solution'}
        </button>
      </div>

      {showHints ? (
        <div className="exercise-drawer hints">
          <strong>Hints</strong>
          <ul>
            {block.hints.map((hint) => (
              <li key={hint}>{hint}</li>
            ))}
          </ul>
        </div>
      ) : null}

      {showSolution ? (
        <div className="exercise-drawer solution">
          <strong>Solution</strong>
          <p>{block.solution}</p>
        </div>
      ) : null}
    </div>
  );
}
