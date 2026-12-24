import { useEffect, useMemo, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ArrowLeft,
  ArrowRight,
  Bookmark,
  CheckCircle2,
  ChevronRight,
  ClipboardCheck,
  Clock,
  PanelLeft,
  StickyNote,
} from 'lucide-react';
import capLessonRaw from '../../data/mock/cap-theorem.mock.json';
import { findTopicById } from '../../data/mockCatalog';
import {
  loadBookmarks,
  loadCompletedSections,
  loadNote,
  saveBookmarks,
  saveCompletedSections,
  saveNote,
} from '../../lib/storage';
import type { DifficultyLevel, LessonDocument } from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { AssessmentPanel } from '../../components/workspace/AssessmentPanel';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import '../../components/workspace/workspace.css';

const ASSESSMENT_STEP_ID = '__assessment__';
const LEVEL_LABELS: Record<DifficultyLevel, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};

const PILOT_LESSON = capLessonRaw as unknown as LessonDocument;

export function LearningWorkspacePage() {
  const { topicId } = useParams();
  const activeTopicId = topicId || PILOT_LESSON.topicId;
  const catalogTopic = findTopicById(activeTopicId);
  const lesson = activeTopicId === PILOT_LESSON.topicId ? PILOT_LESSON : PILOT_LESSON;

  const availableLevels = useMemo(
    () => lesson.levels.map((l) => l.level),
    [lesson.levels],
  );

  const [selectedLevel, setSelectedLevel] = useState<DifficultyLevel>(availableLevels[0]);
  const currentLevelData = useMemo(
    () => lesson.levels.find((l) => l.level === selectedLevel) ?? lesson.levels[0],
    [lesson.levels, selectedLevel],
  );

  const [activeStepId, setActiveStepId] = useState<string>(
    currentLevelData.sections[0]?.id ?? ASSESSMENT_STEP_ID,
  );
  const [navOpen, setNavOpen] = useState(true);
  const [showNotes, setShowNotes] = useState(false);
  const [noteText, setNoteText] = useState(() => loadNote(lesson.topicId));
  const [bookmarked, setBookmarked] = useState(() =>
    loadBookmarks().includes(lesson.topicId),
  );
  const [completedIds, setCompletedIds] = useState<Set<string>>(
    () => new Set(loadCompletedSections(lesson.topicId, selectedLevel)),
  );
  const [assessmentPassed, setAssessmentPassed] = useState(false);

  useEffect(() => {
    setActiveStepId(currentLevelData.sections[0]?.id ?? ASSESSMENT_STEP_ID);
    setCompletedIds(new Set(loadCompletedSections(lesson.topicId, selectedLevel)));
    setAssessmentPassed(false);
  }, [selectedLevel, currentLevelData.sections, lesson.topicId]);

  const orderedStepIds = useMemo(
    () => [...currentLevelData.sections.map((s) => s.id), ASSESSMENT_STEP_ID],
    [currentLevelData.sections],
  );

  const activeStepIndex = orderedStepIds.indexOf(activeStepId);
  const activeSection = currentLevelData.sections.find((s) => s.id === activeStepId);

  const completionPct = useMemo(() => {
    const total = currentLevelData.sections.length;
    if (total === 0) return 0;
    return Math.round((completedIds.size / total) * 100);
  }, [completedIds.size, currentLevelData.sections.length]);

  const toggleSectionDone = (sectionId: string) => {
    setCompletedIds((prev) => {
      const next = new Set(prev);
      if (next.has(sectionId)) next.delete(sectionId);
      else next.add(sectionId);
      saveCompletedSections(lesson.topicId, selectedLevel, Array.from(next));
      return next;
    });
  };

  const handleToggleBookmark = () => {
    const all = new Set(loadBookmarks());
    if (all.has(lesson.topicId)) {
      all.delete(lesson.topicId);
      setBookmarked(false);
    } else {
      all.add(lesson.topicId);
      setBookmarked(true);
    }
    saveBookmarks(Array.from(all));
  };

  const handleNoteChange = (value: string) => {
    setNoteText(value);
    saveNote(lesson.topicId, value);
  };

  const goStep = (delta: number) => {
    const nextIdx = activeStepIndex + delta;
    if (nextIdx >= 0 && nextIdx < orderedStepIds.length) {
      setActiveStepId(orderedStepIds[nextIdx]);
    }
  };

  const isDifferentTopicRequested = topicId && topicId !== PILOT_LESSON.topicId;

  return (
    <div className="workspace-page">
      <nav className="breadcrumbs" aria-label="Breadcrumb">
        <Link to="/library">Library</Link>
        <ChevronRight size={14} />
        <span>Distributed systems and cloud</span>
        <ChevronRight size={14} />
        <strong>{lesson.title}</strong>
      </nav>

      {isDifferentTopicRequested ? (
        <div className="catalog-banner">
          <strong>Pilot Preview:</strong> Full lesson JSON for{' '}
          <code>{catalogTopic?.name ?? topicId}</code> is not authored yet. Showing the pilot{' '}
          <strong>CAP Theorem</strong> lesson.
        </div>
      ) : null}

      <header className="workspace-header card-surface">
        <div className="workspace-header-left">
          <div className="workspace-header-meta">
            <span className="badge badge-lavender">Rev {lesson.revision}</span>
            <span className="topic-id">{lesson.topicId}</span>
            <span className="topic-meta-item">
              <Clock size={13} /> {currentLevelData.estimatedMinutes} min
            </span>
          </div>
          <h1>{lesson.title}</h1>
          <div className="source-list">
            {lesson.sources.map((src) => (
              <span key={`${src.name}-${src.locator}`}>
                Source: {src.name} ({src.locator})
              </span>
            ))}
          </div>
        </div>

        <div className="workspace-header-actions">
          <div className="difficulty-selector" role="tablist" aria-label="Lesson difficulty level">
            {availableLevels.map((level) => {
              const active = level === selectedLevel;
              return (
                <button
                  key={level}
                  type="button"
                  role="tab"
                  aria-selected={active}
                  className={`difficulty-tab ${active ? 'active' : ''}`}
                  onClick={() => setSelectedLevel(level)}
                >
                  {LEVEL_LABELS[level]}
                </button>
              );
            })}
          </div>
          <button
            type="button"
            className="btn btn-secondary btn-icon"
            onClick={() => setNavOpen((v) => !v)}
            aria-label={navOpen ? 'Hide section navigation' : 'Show section navigation'}
            title={navOpen ? 'Hide sections' : 'Show sections'}
          >
            <PanelLeft size={17} />
          </button>
          <button
            type="button"
            className={`btn btn-secondary btn-icon ${bookmarked ? 'bookmarked' : ''}`}
            onClick={handleToggleBookmark}
            aria-label={bookmarked ? 'Remove bookmark' : 'Bookmark lesson'}
            title={bookmarked ? 'Bookmarked' : 'Bookmark lesson'}
          >
            <Bookmark size={17} fill={bookmarked ? 'currentColor' : 'none'} />
          </button>
          <button
            type="button"
            className={`btn ${showNotes ? 'btn-primary' : 'btn-secondary'}`}
            onClick={() => setShowNotes((v) => !v)}
          >
            <StickyNote size={15} />
            Notes
          </button>
        </div>
      </header>

      <section className="workspace-objectives" aria-label="Learning objectives">
        <strong>Learning Objectives</strong>
        <ul>
          {currentLevelData.objectives.map((obj) => (
            <li key={obj}>{obj}</li>
          ))}
        </ul>
      </section>

      {showNotes ? (
        <section className="notes-panel card-surface" aria-label="Private notes">
          <div className="section-nav-top">
            <span>Private Notes (stored locally in Phase 2)</span>
            <span>{noteText.length} chars</span>
          </div>
          <textarea
            className="input-field notes-textarea"
            value={noteText}
            onChange={(e) => handleNoteChange(e.target.value)}
            placeholder="Write your takeaways, mental models, or questions for CAP Theorem..."
          />
        </section>
      ) : null}

      <div className={`workspace-grid ${navOpen ? '' : 'nav-collapsed'}`}>
        {navOpen ? (
          <aside className="section-nav-panel card-surface">
            <div className="section-nav-top">
              <span>Sections</span>
              <span>{completionPct}%</span>
            </div>
            <ProgressBar value={completionPct} tone="lavender" size="sm" label="Section progress" />
            <nav className="section-nav" aria-label="Lesson sections">
              {currentLevelData.sections.map((section, idx) => {
                const isActive = activeStepId === section.id;
                const isDone = completedIds.has(section.id);
                return (
                  <button
                    key={section.id}
                    type="button"
                    className={`section-nav-item ${isActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                    onClick={() => setActiveStepId(section.id)}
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
                  activeStepId === ASSESSMENT_STEP_ID ? 'active' : ''
                } ${assessmentPassed ? 'done' : ''}`}
                onClick={() => setActiveStepId(ASSESSMENT_STEP_ID)}
                aria-current={activeStepId === ASSESSMENT_STEP_ID ? 'step' : undefined}
              >
                <span className="section-nav-index">
                  {assessmentPassed ? <CheckCircle2 size={14} /> : <ClipboardCheck size={14} />}
                </span>
                <span className="section-nav-label">Assessment</span>
              </button>
            </nav>
          </aside>
        ) : null}

        <div className="reading-column">
          <article className="reading-card card-surface">
            <div className="reading-inner">
              {activeStepId === ASSESSMENT_STEP_ID ? (
                <AssessmentPanel
                  assessment={currentLevelData.assessment}
                  levelLabel={selectedLevel[0].toUpperCase() + selectedLevel.slice(1)}
                  onPass={() => setAssessmentPassed(true)}
                />
              ) : activeSection ? (
                <>
                  <div className="reading-section-header">
                    <div>
                      <span className="badge badge-neutral">
                        Section {activeStepIndex + 1} of {currentLevelData.sections.length}
                      </span>
                      <h2>{activeSection.title}</h2>
                    </div>

                    <button
                      type="button"
                      className={`btn ${
                        completedIds.has(activeSection.id) ? 'btn-primary' : 'btn-secondary'
                      }`}
                      onClick={() => toggleSectionDone(activeSection.id)}
                    >
                      <CheckCircle2 size={15} />
                      {completedIds.has(activeSection.id) ? 'Completed' : 'Mark complete'}
                    </button>
                  </div>

                  {activeSection.blocks.map((block) => (
                    <ContentBlockRenderer key={block.id} block={block} />
                  ))}
                </>
              ) : null}

              <footer className="step-footer">
                <button
                  type="button"
                  className="btn btn-secondary"
                  disabled={activeStepIndex <= 0}
                  onClick={() => goStep(-1)}
                >
                  <ArrowLeft size={15} /> Previous
                </button>

                <span className="stat-subtext">
                  Step {activeStepIndex + 1} of {orderedStepIds.length}
                </span>

                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={activeStepIndex >= orderedStepIds.length - 1}
                  onClick={() => goStep(1)}
                >
                  Next <ArrowRight size={15} />
                </button>
              </footer>
            </div>
          </article>
        </div>
      </div>
    </div>
  );
}
