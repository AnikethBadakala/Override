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
  ApiError,
  createBookmarkEntry,
  createNote,
  deleteNote,
  fetchBookmarksFiltered,
  fetchNotes,
  fetchPublishedLessonByTopic,
  fetchTopicProgress,
  removeBookmarkById,
  saveLearningPosition,
  toggleObjectiveProgress,
  toggleSectionProgress,
  updateNote,
} from '../../lib/api';
import { useEngagementTracking } from '../../lib/useEngagementTracking';
import type {
  AssessmentSubmitResult,
  BookmarkItem,
  DifficultyLevel,
  LearnerLessonResponse,
  PersonalNoteItem,
  TopicSectionSearchMatch,
} from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Toast } from '../../components/SharedUI';
import { AssessmentPanel } from '../../components/workspace/AssessmentPanel';
import { HierarchyNavTree } from '../../components/workspace/HierarchyNavTree';
import { TopicSearchBar } from '../../components/workspace/TopicSearchBar';
import { HighlightedText } from '../../components/search/HighlightedText';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import {
  collectAllNodeIds,
  flattenLevelSections,
  getAncestorIdsForSection,
  hasHierarchy,
} from '../../lib/lessonHierarchy';
import '../../components/workspace/workspace.css';

const ASSESSMENT_STEP_ID = '__assessment__';
const LEVEL_LABELS: Record<DifficultyLevel, string> = {
  beginner: 'Beginner',
  intermediate: 'Intermediate',
  advanced: 'Advanced',
};
const LEVEL_EXPERIENCE_LABELS: Record<DifficultyLevel, string> = {
  beginner: 'Up to 2 Years of Experience',
  intermediate: '3–5 Years of Experience',
  advanced: '8+ Years of Experience',
};

export function LearningWorkspacePage() {
  const { topicId } = useParams();
  const [searchParams, setSearchParams] = useSearchParams();
  const highlightQuery = (searchParams.get('hl') ?? '').trim();

  const [lessonResponse, setLessonResponse] = useState<LearnerLessonResponse | null>(null);
  const [loading, setLoading] = useState(Boolean(topicId));
  const [notFound, setNotFound] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [selectedLevel, setSelectedLevel] = useState<DifficultyLevel>('beginner');
  const [activeStepId, setActiveStepId] = useState<string>(ASSESSMENT_STEP_ID);
  const [navOpen, setNavOpen] = useState(true);
  const [showNotes, setShowNotes] = useState(false);
  const [expandedNodeIds, setExpandedNodeIds] = useState<Set<string>>(new Set());

  // Persisted state from backend (topic, difficulty, and section bookmarks)
  const [topicBookmarks, setTopicBookmarks] = useState<BookmarkItem[]>([]);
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
  const searchParamsRef = useRef(searchParams);
  searchParamsRef.current = searchParams;
  const readingContentRef = useRef<HTMLDivElement>(null);
  const [scrollHitSeq, setScrollHitSeq] = useState(0);
  const initialHasSectionParam = Boolean(searchParams.get('section'));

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
        fetchBookmarksFiltered({}, signal).catch(() => [] as BookmarkItem[]),
        fetchNotes(topicId, signal).catch(() => []),
      ]);
      setLessonResponse(data);
      setTopicBookmarks(bookmarksRes.filter((b) => b.topicId === data.topicId));
      setNotes(notesRes);

      const requestedLevel = searchParamsRef.current.get('level') as DifficultyLevel | null;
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
  }, [topicId]);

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

  const flattenedSections = useMemo(
    () => flattenLevelSections(currentLevelData),
    [currentLevelData],
  );

  const isHierarchicalLevel = useMemo(
    () => hasHierarchy(currentLevelData),
    [currentLevelData],
  );

  const allHierarchyNodeIds = useMemo(
    () => collectAllNodeIds(currentLevelData?.chapters),
    [currentLevelData?.chapters],
  );

  const navStorageKey = lessonResponse
    ? `override:nav:${lessonResponse.topicId}:${selectedLevel}`
    : null;

  // Restore expanded/collapsed hierarchy state per topic + difficulty level
  useEffect(() => {
    if (!isHierarchicalLevel || !navStorageKey) {
      setExpandedNodeIds(new Set());
      return;
    }
    try {
      const saved = localStorage.getItem(navStorageKey);
      if (saved) {
        const parsed = JSON.parse(saved);
        if (Array.isArray(parsed)) {
          setExpandedNodeIds(new Set(parsed.filter((x): x is string => typeof x === 'string')));
          return;
        }
      }
    } catch {
      // Ignore storage errors
    }
    // Default: expand first chapter so learners see immediate structure without overcrowding
    const firstChapterId = currentLevelData?.chapters?.[0]?.id;
    setExpandedNodeIds(firstChapterId ? new Set([firstChapterId]) : new Set());
  }, [isHierarchicalLevel, navStorageKey, currentLevelData?.chapters]);

  // Persist expanded/collapsed state
  useEffect(() => {
    if (!isHierarchicalLevel || !navStorageKey) return;
    try {
      localStorage.setItem(navStorageKey, JSON.stringify([...expandedNodeIds]));
    } catch {
      // Ignore storage errors
    }
  }, [isHierarchicalLevel, navStorageKey, expandedNodeIds]);

  // Automatically expand ancestors of the currently active section
  useEffect(() => {
    if (!isHierarchicalLevel || !currentLevelData || !activeStepId || activeStepId === ASSESSMENT_STEP_ID) return;
    const ancestors = getAncestorIdsForSection(currentLevelData, activeStepId);
    if (ancestors.length === 0) return;
    setExpandedNodeIds((prev) => {
      let changed = false;
      const next = new Set(prev);
      for (const id of ancestors) {
        if (!next.has(id)) {
          next.add(id);
          changed = true;
        }
      }
      return changed ? next : prev;
    });
  }, [isHierarchicalLevel, currentLevelData, activeStepId]);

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
          const levelSections = flattenLevelSections(currentLevelData);
          const validIds = new Set([
            ...levelSections.map((s) => s.section.id),
            ...(currentLevelData.assessment ? [ASSESSMENT_STEP_ID] : []),
          ]);
          const requestedSection = searchParams.get('section');
          if (requestedSection && validIds.has(requestedSection)) {
            setActiveStepId(requestedSection);
          } else if (prog.lastVisitedSectionId && validIds.has(prog.lastVisitedSectionId)) {
            setActiveStepId(prog.lastVisitedSectionId);
          } else {
            setActiveStepId(levelSections[0]?.section.id ?? ASSESSMENT_STEP_ID);
          }
        }
      })
      .catch(() => {
        if (controller.signal.aborted) return;
        const levelSections = flattenLevelSections(currentLevelData);
        setActiveStepId(levelSections[0]?.section.id ?? ASSESSMENT_STEP_ID);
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
      ...flattenedSections.map((s) => s.section.id),
      ...(currentLevelData.assessment ? [ASSESSMENT_STEP_ID] : []),
    ];
  }, [currentLevelData, flattenedSections]);

  const activeStepIndex = orderedStepIds.indexOf(activeStepId);
  const activeSectionEntry = useMemo(
    () => flattenedSections.find((s) => s.section.id === activeStepId) ?? null,
    [flattenedSections, activeStepId],
  );
  const activeSection = activeSectionEntry?.section ?? null;

  const completionPct = useMemo(() => {
    const validIds = new Set(flattenedSections.map((s) => s.section.id));
    const total = validIds.size;
    if (total === 0) return 0;
    let done = 0;
    for (const id of validIds) {
      if (completedIds.has(id)) done += 1;
    }
    return Math.round((done / total) * 100);
  }, [completedIds, flattenedSections]);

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

  // Active learning time tracking (paused when tab hidden or after 120s inactivity)
  useEngagementTracking({
    enabled: Boolean(lessonResponse && activeStepId),
    topicId: lessonResponse?.topicId,
    difficultyLevel: selectedLevel,
    lessonRevision: lessonResponse?.revision,
    sectionId: activeStepId,
  });

  // Sync URL query parameters with selected difficulty & section so direct URLs survive refresh
  const selectLevelWithUrl = useCallback(
    (level: DifficultyLevel) => {
      setSelectedLevel(level);
      setSearchParams((prev) => {
        const next = new URLSearchParams(prev);
        next.set('level', level);
        next.delete('section');
        return next;
      }, { replace: true });
    },
    [setSearchParams],
  );

  const selectStepWithUrl = useCallback(
    (stepId: string) => {
      setActiveStepId(stepId);
      setSearchParams((prev) => {
        const next = new URLSearchParams(prev);
        next.set('level', selectedLevel);
        if (stepId !== ASSESSMENT_STEP_ID) {
          next.set('section', stepId);
        } else {
          next.delete('section');
        }
        return next;
      }, { replace: true });
    },
    [selectedLevel, setSearchParams],
  );

  const handleNavigateSearchMatch = useCallback(
    (match: TopicSectionSearchMatch, query: string) => {
      const targetKey = lessonResponse
        ? `${lessonResponse.topicId}:${match.difficultyLevel}:${lessonResponse.revision}`
        : '';
      if (targetKey) {
        restoredPositionRef.current = targetKey;
      }
      setSelectedLevel(match.difficultyLevel);
      setActiveStepId(match.sectionId);
      setSearchParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          next.set('level', match.difficultyLevel);
          next.set('section', match.sectionId);
          if (query.trim()) {
            next.set('hl', query.trim());
          } else {
            next.delete('hl');
          }
          return next;
        },
        { replace: true },
      );
      setScrollHitSeq((n) => n + 1);
    },
    [lessonResponse, setSearchParams],
  );

  const handleDismissSearchHighlight = useCallback(() => {
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        next.delete('hl');
        return next;
      },
      { replace: true },
    );
  }, [setSearchParams]);

  // Scroll to the first highlighted search match after direct navigation or refresh.
  useEffect(() => {
    if (!highlightQuery || !activeSection) return;
    const timer = window.setTimeout(() => {
      const container = readingContentRef.current;
      if (!container) return;
      const firstHit = container.querySelector('mark.search-highlight');
      if (firstHit instanceof HTMLElement) {
        firstHit.scrollIntoView({ behavior: 'smooth', block: 'center' });
      }
    }, 120);
    return () => window.clearTimeout(timer);
  }, [highlightQuery, activeSection, scrollHitSeq]);

  const topicLevelBookmark = useMemo(
    () => topicBookmarks.find((b) => (b.bookmarkType ?? 'topic') === 'topic'),
    [topicBookmarks],
  );

  const difficultyBookmark = useMemo(
    () => topicBookmarks.find((b) => b.bookmarkType === 'difficulty' && b.difficultyLevel === selectedLevel),
    [topicBookmarks, selectedLevel],
  );

  const getSectionBookmark = useCallback(
    (sectionId: string) =>
      topicBookmarks.find(
        (b) => b.bookmarkType === 'section' && b.difficultyLevel === selectedLevel && b.sectionId === sectionId,
      ),
    [topicBookmarks, selectedLevel],
  );

  const handleToggleTopicBookmark = async () => {
    if (!lessonResponse || bookmarkBusy) return;
    setBookmarkBusy(true);
    try {
      if (topicLevelBookmark) {
        await removeBookmarkById(topicLevelBookmark.id);
        setTopicBookmarks((prev) => prev.filter((b) => b.id !== topicLevelBookmark.id));
        setToastMsg('Topic bookmark removed.');
      } else {
        const created = await createBookmarkEntry({
          topicId: lessonResponse.topicId,
          bookmarkType: 'topic',
          lessonRevision: lessonResponse.revision,
        });
        setTopicBookmarks((prev) => [...prev.filter((b) => b.id !== created.id), created]);
        setToastMsg('Topic bookmarked.');
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update bookmark.');
    } finally {
      setBookmarkBusy(false);
    }
  };

  const handleToggleDifficultyBookmark = async () => {
    if (!lessonResponse || bookmarkBusy) return;
    setBookmarkBusy(true);
    try {
      if (difficultyBookmark) {
        await removeBookmarkById(difficultyBookmark.id);
        setTopicBookmarks((prev) => prev.filter((b) => b.id !== difficultyBookmark.id));
        setToastMsg(`${LEVEL_LABELS[selectedLevel]} bookmark removed.`);
      } else {
        const created = await createBookmarkEntry({
          topicId: lessonResponse.topicId,
          bookmarkType: 'difficulty',
          difficultyLevel: selectedLevel,
          lessonRevision: lessonResponse.revision,
        });
        setTopicBookmarks((prev) => [...prev.filter((b) => b.id !== created.id), created]);
        setToastMsg(`${LEVEL_LABELS[selectedLevel]} level bookmarked.`);
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update difficulty bookmark.');
    } finally {
      setBookmarkBusy(false);
    }
  };

  const handleToggleSectionBookmark = async (sectionId: string, sectionTitle: string) => {
    if (!lessonResponse || bookmarkBusy) return;
    setBookmarkBusy(true);
    const existing = getSectionBookmark(sectionId);
    try {
      if (existing) {
        await removeBookmarkById(existing.id);
        setTopicBookmarks((prev) => prev.filter((b) => b.id !== existing.id));
        setToastMsg('Section bookmark removed.');
      } else {
        const created = await createBookmarkEntry({
          topicId: lessonResponse.topicId,
          bookmarkType: 'section',
          difficultyLevel: selectedLevel,
          sectionId,
          sectionTitle,
          hierarchyPath: activeSectionEntry?.hierarchyPath ?? null,
          lessonRevision: lessonResponse.revision,
        });
        setTopicBookmarks((prev) => [...prev.filter((b) => b.id !== created.id), created]);
        setToastMsg('Section bookmarked.');
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update section bookmark.');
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
            <span className="badge badge-neutral">
              {LEVEL_EXPERIENCE_LABELS[selectedLevel]}
            </span>
          </div>
          <h1>{lesson.title}</h1>
          {lesson.description ? (
            <p className="page-subtitle" style={{ marginTop: '0.25rem' }}>
              {lesson.description}
            </p>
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
                  title={LEVEL_EXPERIENCE_LABELS[level]}
                  className={`difficulty-tab ${active ? 'active' : ''}`}
                  onClick={() => selectLevelWithUrl(level)}
                >
                  {LEVEL_LABELS[level]}
                  {passed ? ' ✓' : ''}
                </button>
              );
            })}
          </div>
          <button
            type="button"
            className={`btn btn-secondary btn-icon ${difficultyBookmark ? 'bookmarked' : ''}`}
            disabled={bookmarkBusy}
            onClick={() => void handleToggleDifficultyBookmark()}
            aria-label={difficultyBookmark ? `Remove ${LEVEL_LABELS[selectedLevel]} bookmark` : `Bookmark ${LEVEL_LABELS[selectedLevel]} level`}
            title={difficultyBookmark ? `${LEVEL_LABELS[selectedLevel]} level bookmarked` : `Bookmark ${LEVEL_LABELS[selectedLevel]} level`}
          >
            <Bookmark size={15} fill={difficultyBookmark ? 'currentColor' : 'none'} />
          </button>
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
            className={`btn btn-secondary btn-icon ${topicLevelBookmark ? 'bookmarked' : ''}`}
            disabled={bookmarkBusy}
            onClick={() => void handleToggleTopicBookmark()}
            aria-label={topicLevelBookmark ? 'Remove topic bookmark' : 'Bookmark topic'}
            title={topicLevelBookmark ? 'Topic bookmarked' : 'Bookmark entire topic'}
          >
            <Bookmark size={17} fill={topicLevelBookmark ? 'currentColor' : 'none'} />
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

      <TopicSearchBar
        topicId={lessonResponse.topicId}
        initialQuery={highlightQuery}
        autoOpenResults={Boolean(highlightQuery) && !initialHasSectionParam}
        onNavigateMatch={handleNavigateSearchMatch}
        onDismissHighlight={handleDismissSearchHighlight}
      />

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
            {isHierarchicalLevel ? (
              <HierarchyNavTree
                directSections={currentLevelData.sections}
                chapters={currentLevelData.chapters}
                activeStepId={activeStepId}
                completedIds={completedIds}
                expandedIds={expandedNodeIds}
                onToggleNode={(nodeId) => {
                  setExpandedNodeIds((prev) => {
                    const next = new Set(prev);
                    if (next.has(nodeId)) next.delete(nodeId);
                    else next.add(nodeId);
                    return next;
                  });
                }}
                onSelectSection={selectStepWithUrl}
                onExpandAll={() => setExpandedNodeIds(new Set(allHierarchyNodeIds))}
                onCollapseAll={() => setExpandedNodeIds(new Set())}
                showAssessment={Boolean(currentLevelData.assessment)}
                assessmentStepId={ASSESSMENT_STEP_ID}
                assessmentPassed={passedLevels.has(selectedLevel)}
              />
            ) : (
              <nav className="section-nav" aria-label="Lesson sections">
                {flattenedSections.map(({ section }, idx) => {
                  const isActive = activeStepId === section.id;
                  const isDone = completedIds.has(section.id);
                  return (
                    <button
                      key={section.id}
                      type="button"
                      className={`section-nav-item ${isActive ? 'active' : ''} ${isDone ? 'done' : ''}`}
                      onClick={() => selectStepWithUrl(section.id)}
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
                    onClick={() => selectStepWithUrl(ASSESSMENT_STEP_ID)}
                    aria-current={activeStepId === ASSESSMENT_STEP_ID ? 'step' : undefined}
                  >
                    <span className="section-nav-index">
                      {passedLevels.has(selectedLevel) ? <CheckCircle2 size={14} /> : <ClipboardCheck size={14} />}
                    </span>
                    <span className="section-nav-label">Assessment</span>
                  </button>
                ) : null}
              </nav>
            )}
          </aside>
        ) : null}

        <div className="reading-column">
          <article className="reading-card card-surface">
            <div className="reading-inner" ref={readingContentRef}>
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
                      {activeSectionEntry?.hierarchyPath ? (
                        <div className="hierarchy-reading-path" aria-label="Section hierarchy path">
                          {activeSectionEntry.hierarchyPath}
                        </div>
                      ) : null}
                      <span className="badge badge-neutral">
                        Section {activeStepIndex + 1} of {flattenedSections.length}
                      </span>
                      {highlightQuery ? (
                        <button
                          type="button"
                          className="badge badge-amber search-match-pill"
                          onClick={handleDismissSearchHighlight}
                          title="Clear search highlight"
                          style={{ marginLeft: '0.4rem', border: 'none', cursor: 'pointer' }}
                        >
                          Highlight: “{highlightQuery}” ×
                        </button>
                      ) : null}
                      <h2>
                        <HighlightedText text={activeSection.title} query={highlightQuery} />
                      </h2>
                    </div>

                    <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap' }}>
                      <button
                        type="button"
                        className={`btn ${getSectionBookmark(activeSection.id) ? 'btn-primary' : 'btn-secondary'}`}
                        disabled={bookmarkBusy}
                        onClick={() => void handleToggleSectionBookmark(activeSection.id, activeSection.title)}
                        aria-label={getSectionBookmark(activeSection.id) ? 'Remove section bookmark' : 'Bookmark this section'}
                      >
                        <Bookmark size={14} fill={getSectionBookmark(activeSection.id) ? 'currentColor' : 'none'} />
                        {getSectionBookmark(activeSection.id) ? 'Saved' : 'Save section'}
                      </button>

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
                  </div>
                  <p className="stat-subtext" style={{ marginTop: '-0.35rem', marginBottom: '0.75rem' }}>
                    Active learning time is estimated while this tab is visible and active (paused when hidden or idle). No keystrokes are recorded.
                  </p>

                  {activeSection.blocks.map((block) => (
                    <ContentBlockRenderer
                      key={block.id}
                      block={block}
                      highlightQuery={highlightQuery}
                    />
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

              {lesson.sources.length > 0 ? (
                <details
                  className="card-surface"
                  style={{ marginTop: '1.25rem', padding: '0.85rem 1rem', borderRadius: 'var(--radius-md)' }}
                >
                  <summary style={{ cursor: 'pointer', fontWeight: 600, fontSize: '0.92rem' }}>
                    References &amp; Sources ({lesson.sources.length})
                  </summary>
                  <ul
                    style={{
                      margin: '0.75rem 0 0',
                      paddingLeft: '1.2rem',
                      display: 'grid',
                      gap: '0.45rem',
                      fontSize: '0.88rem',
                    }}
                  >
                    {lesson.sources.map((src) => {
                      const trimmedLocator = src.locator.trim();
                      const isSafeUrl = /^https?:\/\//i.test(trimmedLocator);
                      return (
                        <li key={`${src.name}-${trimmedLocator}`} style={{ overflowWrap: 'anywhere', wordBreak: 'break-word' }}>
                          <strong>{src.name}</strong>{' '}
                          {isSafeUrl ? (
                            <a
                              href={trimmedLocator}
                              target="_blank"
                              rel="noopener noreferrer"
                              style={{ color: 'var(--color-lavender)', textDecoration: 'underline' }}
                            >
                              {trimmedLocator}
                            </a>
                          ) : (
                            <span className="stat-subtext">({trimmedLocator})</span>
                          )}
                        </li>
                      );
                    })}
                  </ul>
                </details>
              ) : null}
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
