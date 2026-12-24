import { CheckCircle2, ClipboardCheck } from 'lucide-react';
import type { LessonSection } from '../../types/lesson';

export const ASSESSMENT_STEP_ID = '__assessment__';

interface LessonSectionNavigatorProps {
  sections: LessonSection[];
  activeId: string;
  completedIds: Set<string>;
  assessmentPassed: boolean;
  onSelect: (id: string) => void;
}

export function LessonSectionNavigator({
  sections,
  activeId,
  completedIds,
  assessmentPassed,
  onSelect,
}: LessonSectionNavigatorProps) {
  return (
    <nav className="section-nav" aria-label="Lesson sections">
      {sections.map((section, idx) => {
        const isActive = activeId === section.id;
        const isDone = completedIds.has(section.id);
        return (
          <button
            key={section.id}
            type="button"
            className={`section-nav-item ${isActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
            onClick={() => onSelect(section.id)}
            aria-current={isActive ? 'step' : undefined}
          >
            <span className="section-nav-index">
              {isDone ? <CheckCircle2 size={14} /> : idx + 1}
            </span>
            <span className="section-nav-label">{section.title}</span>
          </button>
        );
      })}

      <button
        type="button"
        className={`section-nav-item assessment-step ${
          activeId === ASSESSMENT_STEP_ID ? 'active' : ''
        } ${assessmentPassed ? 'done' : ''}`}
        onClick={() => onSelect(ASSESSMENT_STEP_ID)}
        aria-current={activeId === ASSESSMENT_STEP_ID ? 'step' : undefined}
      >
        <span className="section-nav-index">
          {assessmentPassed ? <CheckCircle2 size={14} /> : <ClipboardCheck size={14} />}
        </span>
        <span className="section-nav-label">Assessment</span>
      </button>
    </nav>
  );
}
