import { useState } from 'react';
import { RotateCcw } from 'lucide-react';
import type { FlashcardBlockData } from '../../types/lesson';

interface FlashcardProps {
  block: FlashcardBlockData;
}

export function Flashcard({ block }: FlashcardProps) {
  const [flipped, setFlipped] = useState(false);

  return (
    <button
      type="button"
      className={`flashcard ${flipped ? 'flipped' : ''}`}
      onClick={() => setFlipped((v) => !v)}
      aria-pressed={flipped}
    >
      <div className="flashcard-top">
        <span className={`badge ${flipped ? 'badge-success' : 'badge-lavender'}`}>
          {flipped ? 'Answer' : 'Flashcard Prompt'}
        </span>
        <span className="flashcard-hint">
          <RotateCcw size={13} /> Click to flip
        </span>
      </div>
      <p className="flashcard-text">{flipped ? block.back : block.front}</p>
    </button>
  );
}
