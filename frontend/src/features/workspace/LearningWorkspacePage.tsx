import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import {
  ArrowLeft,
  ArrowRight,
  Bookmark,
  BookOpen,
  CheckCircle2,
  ChevronRight,
  ClipboardCheck,
  Clock,
  PanelLeft,
  Plus,
  StickyNote,
  Trash2,
} from 'lucide-react';
import {
  addBookmark,
  ApiError,
  createNote,
  deleteNote,
  fetchBookmarks,
  fetchNotes,
  fetchPublishedLessonByTopic,
  fetchTopicProgress,
  removeBookmark,
  saveLearningPosition,
  toggleObjectiveProgress,
  toggleSectionProgress,
  updateNote,
} from '../../lib/api';
import type {
  AssessmentSubmitResult,
  DifficultyLevel,
  LearnerLessonResponse,
  PersonalNoteItem,
} from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Toast } from '../../components/SharedUI';
import { AssessmentPanel } from '../../components/workspace/AssessmentPanel';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import '../../components/workspace/workspace.css';

const ASSESSMENT_STEP_ID = '__assessment__';
const LEVEL_LABELS: Record<DifficultyLevel, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};

export function LearningWorkspacePage() {
  const { topicId } = useParams();
  const [searchParams] = useSearchParams();

  const [lessonResponse, setLessonResponse] = useState<LearnerLessonResponse | null>(null);
  const [loading, setLoading] = useState(Boolean(topicId));
  const [notFound, setNotFound] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [selectedLevel, setSelectedLevel] = useState<DifficultyLevel>('beginner');
  const [activeStepId, setActiveStepId] = useState<string>(ASSESSMENT_STEP_ID);
  const [navOpen, setNavOpen] = useState(true);
  const [showNotes, setShowNotes] = useState(false);

  // Persisted state from backend
  const [bookmarked, setBookmarked] = useState(false);
  const [bookmarkBusy, setBookmarkBusy] = useState(false);
  const [completedIds, setCompletedIds] = useState<Set<string>>(new Set());
  const [completedObjectives, setCompletedObjectives] = useState<Set<number>>(new Set());
  const [passedLevels, setPassedLevels] = useState<Set<string>>(new Set());
  const [isMastered, setIsMastered] = useState(false);

  // Notes (multi-note CRUD synced to backend)
  const [notes, setNotes] = useState<PersonalNoteItem[]>([]);
  const [newNoteText, setNewNoteText] = useState('');
  const [attachSection, setAttachSection] = useState(true);
  const [noteBusy, setNoteBusy] = useState(false);
  const [editingNoteId, setEditingNoteId] = useState<string | null>(null);
  const [editingNoteText, setEditingNoteText] = useState('');

  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const restoredPositionRef = useRef<string>('');

  const loadLesson = useCallback(async (signal?: AbortSignal) => {
    if (!topicId) {
      setLessonResponse(null);
      setLoading(false);
      setNotFound(false);
      setError(null);
      return;
    }

    setLoading(true);
    setNotFound(false);
    setError(null);
    restoredPositionRef.current = '';
    try {
      const [data, bookmarksRes, notesRes] = await Promise.all([
        fetchPublishedLessonByTopic(topicId, signal),
        fetchBookmarks(signal).catch(() => []),
        fetchNotes(topicId, signal).catch(() => []),
      ]);
      setLessonResponse(data);
      setBookmarked(bookmarksRes.some((b) => b.topicId === data.topicId));
      setNotes(notesRes);

      const requestedLevel = searchParams.get('level') as DifficultyLevel | null;
      const available = data.document.levels.map((l) => l.level);
      const initialLevel =
        requestedLevel && available.includes(requestedLevel)
          ? requestedLevel
          : (available[0] ?? 'beginner');
      setSelectedLevel(initialLevel);
    } catch (err) {
      if (signal?.aborted) return;
      if (err instanceof ApiError && err.status === 404) {
        setNotFound(true);
        setLessonResponse(null);
      } else {
        setError(err instanceof Error ? err.message : 'Unable to load lesson.');
        setLessonResponse(null);
      }
    } finally {
      if (!signal?.aborted) {
        setLoading(false);
      }
    }
  }, [topicId, searchParams]);

  useEffect(() => {
    const controller = new AbortController();
    void loadLesson(controller.signal);
    return () => controller.abort();
  }, [loadLesson]);

  const lesson = lessonResponse?.document ?? null;

  const availableLevels = useMemo(
    () => lesson?.levels.map((l) => l.level) ?? [],
    [lesson],
  );

  const currentLevelData = useMemo(() => {
    if (!lesson || lesson.levels.length === 0) return null;
    return lesson.levels.find((l) => l.level === selectedLevel) ?? lesson.levels[0];
  }, [lesson, selectedLevel]);

  // Load persisted progress for the selected topic + difficulty + revision
  useEffect(() => {
    if (!lessonResponse || !lesson || !currentLevelData) return;
    const controller = new AbortController();
    const restoreKey = `${lessonResponse.topicId}:${selectedLevel}:${lessonResponse.revision}`;

    fetchTopicProgress(
      lessonResponse.topicId,
      selectedLevel,
      lessonResponse.revision,
      controller.signal,
    )
      .then((prog) => {
        if (controller.signal.aborted) return;
        setCompletedIds(new Set(prog.completedSectionIds));
        setCompletedObjectives(new Set(prog.completedObjectiveIndices));
        setPassedLevels(new Set(prog.passedLevels));
        setIsMastered(prog.isMastered);

        if (restoredPositionRef.current !== restoreKey) {
          restoredPositionRef.current = restoreKey;
          const validIds = new Set([
            ...currentLevelData.sections.map((s) => s.id),
            ...(currentLevelData.assessment ? [ASSESSMENT_STEP_ID] : []),
          ]);
          const requestedSection = searchParams.get('section');
          if (requestedSection && validIds.has(requestedSection)) {
            setActiveStepId(requestedSection);
          } else if (prog.lastVisitedSectionId && validIds.has(prog.lastVisitedSectionId)) {
            setActiveStepId(prog.lastVisitedSectionId);
          } else {
            setActiveStepId(currentLevelData.sections[0]?.id ?? ASSESSMENT_STEP_ID);
          }
        }
      })
      .catch(() => {
        if (controller.signal.aborted) return;
        setActiveStepId(currentLevelData.sections[0]?.id ?? ASSESSMENT_STEP_ID);
      });

    return () => controller.abort();
  }, [lessonResponse, lesson, currentLevelData, selectedLevel, searchParams]);

  // Persist last visited section position (debounced slightly)
  useEffect(() => {
    if (!lessonResponse || !activeStepId) return;
    const timer = window.setTimeout(() => {
      void saveLearningPosition(
        lessonResponse.topicId,
        selectedLevel,
        lessonResponse.revision,
        activeStepId,
      ).catch(() => {
        // Non-critical position save failure
      });
    }, 500);
    return () => window.clearTimeout(timer);
  }, [lessonResponse, selectedLevel, activeStepId]);

  const orderedStepIds = useMemo(() => {
    if (!currentLevelData) return [];
    return [
      ...currentLevelData.sections.map((s) => s.id),
      ...(currentLevelData.assessment ? [ASSESSMENT_STEP_ID] : []),
    ];
  }, [currentLevelData]);

  const activeStepIndex = orderedStepIds.indexOf(activeStepId);
  const activeSection = currentLevelData?.sections.find((s) => s.id === activeStepId);

  const completionPct = useMemo(() => {
    const total = currentLevelData?.sections.length ?? 0;
    if (total === 0) return 0;
    return Math.round((completedIds.size / total) * 100);
  }, [completedIds.size, currentLevelData?.sections.length]);

  const toggleSectionDone = async (sectionId: string) => {
    if (!lessonResponse) return;
    const willComplete = !completedIds.has(sectionId);
    setCompletedIds((prev) => {
      const next = new Set(prev);
      if (willComplete) next.add(sectionId);
      else next.delete(sectionId);
      return next;
    });

    try {
      const res = await toggleSectionProgress(
        lessonResponse.topicId,
        sectionId,
        selectedLevel,
        lessonResponse.revision,
        willComplete,
      );
      if (res.xpAwarded > 0) {
        setToastMsg(`Section completed! +${res.xpAwarded} XP earned.`);
      }
    } catch (err) {
      // Revert optimistic update on failure
      setCompletedIds((prev) => {
        const next = new Set(prev);
        if (willComplete) next.delete(sectionId);
        else next.add(sectionId);
        return next;
      });
      setToastMsg(err instanceof Error ? err.message : 'Unable to save section progress.');
    }
  };

  const handleToggleObjective = async (idx: number) => {
    if (!lessonResponse) return;
    const willComplete = !completedObjectives.has(idx);
    setCompletedObjectives((prev) => {
      const next = new Set(prev);
      if (willComplete) next.add(idx);
      else next.delete(idx);
      return next;
    });
    try {
      await toggleObjectiveProgress(
        lessonResponse.topicId,
        idx,
        selectedLevel,
        lessonResponse.revision,
        willComplete,
      );
    } catch {
      setCompletedObjectives((prev) => {
        const next = new Set(prev);
        if (willComplete) next.delete(idx);
        else next.add(idx);
        return next;
      });
    }
  };

  const handleToggleBookmark = async () => {
    if (!lessonResponse || bookmarkBusy) return;
    setBookmarkBusy(true);
    try {
      if (bookmarked) {
        await removeBookmark(lessonResponse.topicId);
        setBookmarked(false);
        setToastMsg('Bookmark removed.');
      } else {
        await addBookmark(lessonResponse.topicId);
        setBookmarked(true);
        setToastMsg('Lesson bookmarked.');
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update bookmark.');
    } finally {
      setBookmarkBusy(false);
    }
  };

  const handleCreateNote = async () => {
    if (!lessonResponse || !newNoteText.trim() || noteBusy) return;
    setNoteBusy(true);
    try {
      const sectionRef =
        attachSection && activeStepId !== ASSESSMENT_STEP_ID ? activeStepId : null;
      const created = await createNote(lessonResponse.topicId, newNoteText.trim(), sectionRef);
      setNotes((prev) => [created, ...prev]);
      setNewNoteText('');
      setToastMsg('Note saved to your account.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to save note.');
    } finally {
      setNoteBusy(false);
    }
  };

  const handleSaveNoteEdit = async (noteId: string) => {
    if (!editingNoteText.trim() || noteBusy) return;
    setNoteBusy(true);
    try {
      const updated = await updateNote(noteId, editingNoteText.trim());
      setNotes((prev) => prev.map((n) => (n.id === noteId ? updated : n)));
      setEditingNoteId(null);
      setEditingNoteText('');
      setToastMsg('Note updated.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update note.');
    } finally {
      setNoteBusy(false);
    }
  };

  const handleDeleteNote = async (noteId: string) => {
    if (noteBusy) return;
    setNoteBusy(true);
    try {
      await deleteNote(noteId);
      setNotes((prev) => prev.filter((n) => n.id !== noteId));
      setToastMsg('Note deleted.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to delete note.');
    } finally {
      setNoteBusy(false);
    }
  };

  const handleAssessmentResult = (result: AssessmentSubmitResult) => {
    if (result.passed) {
      setPassedLevels((prev) => new Set([...prev, result.difficultyLevel]));
      if (result.topicMasteredNow) {
        setIsMastered(true);
        setToastMsg(`Topic mastered! +${result.xpAwarded} XP awarded.`);
      } else if (result.xpAwarded > 0) {
        setToastMsg(`Assessment passed! +${result.xpAwarded} XP earned.`);
      } else {
        setToastMsg('Assessment passed! Progress updated.');
      }
    }
  };

  const goStep = (delta: number) => {
    const nextIdx = activeStepIndex + delta;
    if (nextIdx >= 0 && nextIdx < orderedStepIds.length) {
      setActiveStepId(orderedStepIds[nextIdx]);
    }
  };

  if (!topicId) {
    return (
      <div className="workspace-page">
        <EmptyState
          icon={<BookOpen size={22} />}
          title="Select a topic to start learning"
          description="Browse the Knowledge Library and open any topic marked Available."
          action={
            <Link to="/library" className="btn btn-primary">
              Open Library
            </Link>
          }
        />
      </div>
    );
  }

  if (loading) {
    return (
      <div className="workspace-page">
        <LoadingState label="Loading published lesson..." />
      </div>
    );
  }

  if (notFound) {
    return (
      <div className="workspace-page">
        <EmptyState
          icon={<BookOpen size={22} />}
          title="Lesson coming soon"
          description="No active published lesson is available for this topic yet."
          action={
            <Link to="/library" className="btn btn-primary">
              Back to Library
            </Link>
          }
        />
      </div>
    );
  }

  if (error || !lessonResponse || !lesson || !currentLevelData) {
    return (
      <div className="workspace-page">
        <ErrorState
          title="Unable to load lesson"
          message={error ?? 'Lesson content could not be loaded.'}
          onRetry={() => void loadLesson()}
        />
      </div>
    );
  }

  return (
    <div className="workspace-page">
      <nav className="breadcrumbs" aria-label="Breadcrumb">
        <Link to="/library">Library</Link>
        {lessonResponse.trackName ? (
          <>
            <ChevronRight size={14} />
            <span>{lessonResponse.trackName}</span>
          </>
        ) : null}
        {lessonResponse.moduleName ? (
          <>
            <ChevronRight size={14} />
            <span>{lessonResponse.moduleName}</span>
          </>
        ) : null}
        <ChevronRight size={14} />
        <strong>{lesson.title}</strong>
      </nav>

      <header className="workspace-header card-surface">
        <div className="workspace-header-left">
          <div className="workspace-header-meta">
            <span className="badge badge-lavender">Rev {lessonResponse.revision}</span>
            {isMastered ? <span className="badge badge-success">Mastered</span> : null}
            <span className="topic-meta-item">
              <Clock size={13} /> {currentLevelData.estimatedMinutes} min
            </span>
          </div>
          <h1>{lesson.title}</h1>
          {lesson.sources.length > 0 ? (
            <div className="source-list">
              {lesson.sources.map((src) => (
                <span key={`${src.name}-${src.locator}`}>
                  Source: {src.name} ({src.locator})
                </span>
              ))}
            </div>
          ) : null}
        </div>

        <div className="workspace-header-actions">
          <div className="difficulty-selector" role="tablist" aria-label="Lesson difficulty level">
            {availableLevels.map((level) => {
              const active = level === selectedLevel;
              const passed = passedLevels.has(level);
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
                  {passed ? ' ✓' : ''}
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
            disabled={bookmarkBusy}
            onClick={() => void handleToggleBookmark()}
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
            Notes ({notes.length})
          </button>
        </div>
      </header>

      {currentLevelData.objectives.length > 0 ? (
        <section className="workspace-objectives" aria-label="Learning objectives">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '0.4rem' }}>
            <strong>Learning Objectives</strong>
            <span className="stat-subtext">
              {completedObjectives.size} / {currentLevelData.objectives.length} checked
            </span>
          </div>
          <ul style={{ listStyle: 'none', padding: 0, margin: 0, display: 'grid', gap: '0.35rem' }}>
            {currentLevelData.objectives.map((obj, idx) => (
              <li key={obj}>
                <label style={{ display: 'flex', alignItems: 'flex-start', gap: '0.5rem', cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={completedObjectives.has(idx)}
                    onChange={() => void handleToggleObjective(idx)}
                    style={{ marginTop: '0.2rem' }}
                  />
                  <span style={{ textDecoration: completedObjectives.has(idx) ? 'line-through' : 'none', opacity: completedObjectives.has(idx) ? 0.72 : 1 }}>
                    {obj}
                  </span>
                </label>
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {showNotes ? (
        <section className="notes-panel card-surface" aria-label="Private notes">
          <div className="section-nav-top">
            <span>Private Notes (synced to your account)</span>
            <span>{notes.length} saved</span>
          </div>
          <textarea
            className="input-field notes-textarea"
            value={newNoteText}
            onChange={(e) => setNewNoteText(e.target.value)}
            placeholder={`Write your takeaways, mental models, or questions for ${lesson.title}...`}
          />
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem', marginTop: '0.5rem', flexWrap: 'wrap' }}>
            <label style={{ display: 'flex', alignItems: 'center', gap: '0.4rem', fontSize: '0.84rem' }}>
              <input
                type="checkbox"
                checked={attachSection}
                onChange={(e) => setAttachSection(e.target.checked)}
              />
              Reference current section{activeSection ? ` (${activeSection.title})` : ''}
            </label>
            <button
              type="button"
              className="btn btn-primary"
              disabled={!newNoteText.trim() || noteBusy}
              onClick={() => void handleCreateNote()}
            >
              <Plus size={14} /> Save Note
            </button>
          </div>

          {notes.length > 0 ? (
            <div className="revision-list" style={{ marginTop: '0.85rem' }}>
              {notes.map((n) => (
                <div key={n.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.45rem' }}>
                  {editingNoteId === n.id ? (
                    <>
                      <textarea
                        className="input-field"
                        rows={3}
                        value={editingNoteText}
                        onChange={(e) => setEditingNoteText(e.target.value)}
                      />
                      <div style={{ display: 'flex', gap: '0.4rem', justifyContent: 'flex-end' }}>
                        <button
                          type="button"
                          className="btn btn-secondary"
                          onClick={() => {
                            setEditingNoteId(null);
                            setEditingNoteText('');
                          }}
                        >
                          Cancel
                        </button>
                        <button
                          type="button"
                          className="btn btn-primary"
                          disabled={noteBusy || !editingNoteText.trim()}
                          onClick={() => void handleSaveNoteEdit(n.id)}
                        >
                          Save
                        </button>
                      </div>
                    </>
                  ) : (
                    <>
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                        <span className="stat-subtext">
                          {n.sectionId ? `Section: ${n.sectionId} · ` : ''}
                          {new Date(n.updatedAtUtc).toLocaleString()}
                        </span>
                        <div style={{ display: 'flex', gap: '0.35rem' }}>
                          <button
                            type="button"
                            className="btn btn-ghost"
                            onClick={() => {
                              setEditingNoteId(n.id);
                              setEditingNoteText(n.content);
                            }}
                          >
                            Edit
                          </button>
                          <button
                            type="button"
                            className="btn btn-ghost"
                            aria-label="Delete note"
                            onClick={() => void handleDeleteNote(n.id)}
                          >
                            <Trash2 size={14} />
                          </button>
                        </div>
                      </div>
                      <p style={{ margin: 0, whiteSpace: 'pre-wrap' }}>{n.content}</p>
                    </>
                  )}
                </div>
              ))}
            </div>
          ) : null}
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

              {currentLevelData.assessment ? (
                <button
                  type="button"
                  className={`section-nav-item assessment-step ${
                    activeStepId === ASSESSMENT_STEP_ID ? 'active' : ''
                  } ${passedLevels.has(selectedLevel) ? 'done' : ''}`}
                  onClick={() => setActiveStepId(ASSESSMENT_STEP_ID)}
                  aria-current={activeStepId === ASSESSMENT_STEP_ID ? 'step' : undefined}
                >
                  <span className="section-nav-index">
                    {passedLevels.has(selectedLevel) ? <CheckCircle2 size={14} /> : <ClipboardCheck size={14} />}
                  </span>
                  <span className="section-nav-label">Assessment</span>
                </button>
              ) : null}
            </nav>
          </aside>
        ) : null}

        <div className="reading-column">
          <article className="reading-card card-surface">
            <div className="reading-inner">
              {activeStepId === ASSESSMENT_STEP_ID && currentLevelData.assessment ? (
                <AssessmentPanel
                  assessment={currentLevelData.assessment}
                  levelLabel={LEVEL_LABELS[selectedLevel]}
                  topicId={lessonResponse.topicId}
                  difficultyLevel={selectedLevel}
                  lessonRevision={lessonResponse.revision}
                  gradingAvailable={lessonResponse.gradingAvailable}
                  alreadyPassed={passedLevels.has(selectedLevel)}
                  onResult={handleAssessmentResult}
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
                      onClick={() => void toggleSectionDone(activeSection.id)}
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
                  Step {Math.max(1, activeStepIndex + 1)} of {Math.max(1, orderedStepIds.length)}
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

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
