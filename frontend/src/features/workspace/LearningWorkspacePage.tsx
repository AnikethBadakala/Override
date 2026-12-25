import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent as ReactKeyboardEvent, type PointerEvent as ReactPointerEvent } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import {
  ArrowLeft,
  ArrowRight,
  Bookmark,
  BookOpen,
  CheckCircle2,
  ChevronDown,
  ChevronRight,
  ClipboardCheck,
  Clock,
  PanelLeft,
  Plus,
  RotateCcw,
  StickyNote,
  Trash2,
  X,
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
  buildConceptGroups,
  collectAllNodeIds,
  collectDefaultExpandedNodeIds,
  computeConceptProgress,
  findConceptForSection,
  flattenLevelSections,
  getAncestorIdsForSection,
  hasHierarchy,
} from '../../lib/lessonHierarchy';
import '../../components/workspace/workspace.css';

const ASSESSMENT_STEP_ID = '__assessment__';
const DEFAULT_NAV_WIDTH = 340;
const MIN_NAV_WIDTH = 260;
const MAX_NAV_WIDTH = 560;
const NAV_WIDTH_STORAGE_KEY = 'override:workspace:nav-width';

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

function clampNavWidth(width: number): number {
  const viewportCap =
    typeof window !== 'undefined' ? Math.max(MIN_NAV_WIDTH, Math.floor(window.innerWidth * 0.5)) : MAX_NAV_WIDTH;
  return Math.min(Math.min(MAX_NAV_WIDTH, viewportCap), Math.max(MIN_NAV_WIDTH, Math.round(width)));
}

function readStoredNavWidth(): number {
  try {
    const raw = localStorage.getItem(NAV_WIDTH_STORAGE_KEY);
    if (!raw) return DEFAULT_NAV_WIDTH;
    const parsed = Number(raw);
    if (Number.isFinite(parsed) && parsed > 0) {
      return clampNavWidth(parsed);
    }
  } catch {
    // Ignore storage errors
  }
  return DEFAULT_NAV_WIDTH;
}

function isMobileViewport(): boolean {
  return typeof window !== 'undefined' && window.innerWidth <= 640;
}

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
  const [navOpen, setNavOpen] = useState(() => !isMobileViewport());
  const [navWidth, setNavWidth] = useState<number>(() => readStoredNavWidth());
  const [isResizing, setIsResizing] = useState(false);
  const [showNotes, setShowNotes] = useState(false);
  const [expandedNodeIds, setExpandedNodeIds] = useState<Set<string>>(new Set());
  /** Individual subsection lists inside concept nav nodes — collapsed by default. */
  const [expandedSectionListIds, setExpandedSectionListIds] = useState<Set<string>>(new Set());
  /** Individual collapsible subsection cards on a concept page — expanded by default (empty set = all open). */
  const [collapsedSubsectionIds, setCollapsedSubsectionIds] = useState<Set<string>>(new Set());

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
  const workspaceGridRef = useRef<HTMLDivElement>(null);
  const [scrollHitSeq, setScrollHitSeq] = useState(0);
  const [pendingScrollSectionId, setPendingScrollSectionId] = useState<string | null>(null);
  const initialHasSectionParam = Boolean(searchParams.get('section'));

  // Persist resizable nav panel width
  useEffect(() => {
    try {
      localStorage.setItem(NAV_WIDTH_STORAGE_KEY, String(navWidth));
    } catch {
      // Ignore storage errors
    }
  }, [navWidth]);

  // Clamp navWidth if viewport shrinks
  useEffect(() => {
    const handleResize = () => {
      setNavWidth((prev) => clampNavWidth(prev));
    };
    window.addEventListener('resize', handleResize);
    return () => window.removeEventListener('resize', handleResize);
  }, []);

  const handleResizerPointerDown = useCallback((e: ReactPointerEvent<HTMLDivElement>) => {
    e.preventDefault();
    const startX = e.clientX;
    const startWidth = navWidth;
    setIsResizing(true);

    const onMove = (moveEvent: PointerEvent) => {
      const delta = moveEvent.clientX - startX;
      setNavWidth(clampNavWidth(startWidth + delta));
    };

    const onUp = () => {
      setIsResizing(false);
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
      window.removeEventListener('pointercancel', onUp);
    };

    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
    window.addEventListener('pointercancel', onUp);
  }, [navWidth]);

  const handleResizerKeyDown = useCallback((e: ReactKeyboardEvent<HTMLDivElement>) => {
    const step = e.shiftKey ? 48 : 24;
    if (e.key === 'ArrowRight') {
      e.preventDefault();
      setNavWidth((prev) => clampNavWidth(prev + step));
    } else if (e.key === 'ArrowLeft') {
      e.preventDefault();
      setNavWidth((prev) => clampNavWidth(prev - step));
    } else if (e.key === 'Home') {
      e.preventDefault();
      setNavWidth(MIN_NAV_WIDTH);
    } else if (e.key === 'End') {
      e.preventDefault();
      setNavWidth(clampNavWidth(MAX_NAV_WIDTH));
    }
  }, []);

  const handleResetLayout = useCallback(() => {
    setNavWidth(clampNavWidth(DEFAULT_NAV_WIDTH));
    setToastMsg('Navigation panel width reset to default.');
  }, []);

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

  const conceptGroups = useMemo(
    () => (isHierarchicalLevel ? buildConceptGroups(currentLevelData) : []),
    [isHierarchicalLevel, currentLevelData],
  );

  const allHierarchyNodeIds = useMemo(
    () => collectAllNodeIds(currentLevelData?.chapters),
    [currentLevelData?.chapters],
  );

  const navStorageKey = lessonResponse
    ? `override:nav:${lessonResponse.topicId}:${selectedLevel}`
    : null;

  // Restore expanded/collapsed hierarchy chapter state per topic + difficulty level
  useEffect(() => {
    setExpandedSectionListIds(new Set());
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
    // Default: expand chapters/containers so chapters & concepts are prominently visible,
    // while individual learning subsections inside concepts remain collapsed by default.
    const defaultIds = collectDefaultExpandedNodeIds(currentLevelData?.chapters);
    setExpandedNodeIds(new Set(defaultIds));
  }, [isHierarchicalLevel, navStorageKey, currentLevelData?.chapters]);

  // Persist expanded/collapsed chapter state
  useEffect(() => {
    if (!isHierarchicalLevel || !navStorageKey) return;
    try {
      localStorage.setItem(navStorageKey, JSON.stringify([...expandedNodeIds]));
    } catch {
      // Ignore storage errors
    }
  }, [isHierarchicalLevel, navStorageKey, expandedNodeIds]);

  // Automatically expand ancestor chapter nodes of the currently active section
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
            if (hasHierarchy(currentLevelData)) {
              setPendingScrollSectionId(requestedSection);
            }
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

  const orderedConceptIds = useMemo(() => {
    if (!isHierarchicalLevel || !currentLevelData) return [];
    return [
      ...conceptGroups.map((g) => g.id),
      ...(currentLevelData.assessment ? [ASSESSMENT_STEP_ID] : []),
    ];
  }, [isHierarchicalLevel, currentLevelData, conceptGroups]);

  const activeStepIndex = orderedStepIds.indexOf(activeStepId);
  const activeSectionEntry = useMemo(
    () => flattenedSections.find((s) => s.section.id === activeStepId) ?? null,
    [flattenedSections, activeStepId],
  );
  const activeSection = activeSectionEntry?.section ?? null;

  const activeConcept = useMemo(() => {
    if (!isHierarchicalLevel || activeStepId === ASSESSMENT_STEP_ID) return null;
    return findConceptForSection(conceptGroups, activeStepId) ?? conceptGroups[0] ?? null;
  }, [isHierarchicalLevel, activeStepId, conceptGroups]);

  const activeConceptId =
    activeStepId === ASSESSMENT_STEP_ID ? ASSESSMENT_STEP_ID : (activeConcept?.id ?? '');
  const activeConceptIndex = orderedConceptIds.indexOf(activeConceptId);

  const activeConceptProgress = useMemo(
    () => (activeConcept ? computeConceptProgress(activeConcept, completedIds) : null),
    [activeConcept, completedIds],
  );

  // Reset collapsed subsections whenever switching to a different concept so all subsections start expanded
  const prevConceptIdRef = useRef<string>('');
  useEffect(() => {
    if (!isHierarchicalLevel) return;
    if (activeConceptId && activeConceptId !== prevConceptIdRef.current) {
      prevConceptIdRef.current = activeConceptId;
      setCollapsedSubsectionIds(new Set());
    }
  }, [isHierarchicalLevel, activeConceptId]);

  // Ensure a targeted section (from bookmark, search, jump link, or direct URL) is expanded and scrolled into view
  useEffect(() => {
    if (!isHierarchicalLevel || !pendingScrollSectionId || !activeConcept) return;
    if (!activeConcept.sections.some((s) => s.id === pendingScrollSectionId)) return;

    setCollapsedSubsectionIds((prev) => {
      if (!prev.has(pendingScrollSectionId)) return prev;
      const next = new Set(prev);
      next.delete(pendingScrollSectionId);
      return next;
    });

    const timer = window.setTimeout(() => {
      const el = document.getElementById(`sec-${pendingScrollSectionId}`);
      if (el) {
        const firstHit = highlightQuery ? el.querySelector('mark.search-highlight') : null;
        if (firstHit instanceof HTMLElement) {
          firstHit.scrollIntoView({ behavior: 'smooth', block: 'center' });
        } else {
          el.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }
      }
      setPendingScrollSectionId(null);
    }, 100);

    return () => window.clearTimeout(timer);
  }, [isHierarchicalLevel, pendingScrollSectionId, activeConcept, highlightQuery]);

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
    (stepId: string, shouldScroll = false) => {
      setActiveStepId(stepId);
      if (shouldScroll && stepId !== ASSESSMENT_STEP_ID) {
        setPendingScrollSectionId(stepId);
      }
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
      if (isMobileViewport()) {
        setNavOpen(false);
      }
    },
    [selectedLevel, setSearchParams],
  );

  const selectConceptWithUrl = useCallback(
    (conceptId: string) => {
      if (conceptId === ASSESSMENT_STEP_ID) {
        selectStepWithUrl(ASSESSMENT_STEP_ID, false);
        window.scrollTo({ top: 0, behavior: 'smooth' });
        return;
      }
      const group = conceptGroups.find((g) => g.id === conceptId);
      const firstSectionId = group?.sections[0]?.id;
      if (!firstSectionId) return;
      selectStepWithUrl(firstSectionId, false);
      window.scrollTo({ top: 0, behavior: 'smooth' });
    },
    [conceptGroups, selectStepWithUrl],
  );

  const handleToggleSubsection = useCallback((sectionId: string) => {
    setCollapsedSubsectionIds((prev) => {
      const next = new Set(prev);
      if (next.has(sectionId)) next.delete(sectionId);
      else next.add(sectionId);
      return next;
    });
  }, []);

  const handleExpandAllSubsections = useCallback(() => {
    if (!activeConcept) return;
    setCollapsedSubsectionIds((prev) => {
      const next = new Set(prev);
      for (const sec of activeConcept.sections) next.delete(sec.id);
      return next;
    });
  }, [activeConcept]);

  const handleCollapseAllSubsections = useCallback(() => {
    if (!activeConcept) return;
    setCollapsedSubsectionIds((prev) => {
      const next = new Set(prev);
      for (const sec of activeConcept.sections) next.add(sec.id);
      return next;
    });
  }, [activeConcept]);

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
      setPendingScrollSectionId(match.sectionId);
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
      if (isMobileViewport()) {
        setNavOpen(false);
      }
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
    if (!highlightQuery || (!activeSection && !activeConcept)) return;
    const timer = window.setTimeout(() => {
      const targetContainer =
        isHierarchicalLevel && activeStepId
          ? (document.getElementById(`sec-${activeStepId}`) ?? readingContentRef.current)
          : readingContentRef.current;
      if (!targetContainer) return;
      const firstHit = targetContainer.querySelector('mark.search-highlight');
      if (firstHit instanceof HTMLElement) {
        firstHit.scrollIntoView({ behavior: 'smooth', block: 'center' });
      }
    }, 160);
    return () => window.clearTimeout(timer);
  }, [highlightQuery, activeSection, activeConcept, activeStepId, isHierarchicalLevel, scrollHitSeq]);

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

  const handleToggleSectionBookmark = async (
    sectionId: string,
    sectionTitle: string,
    hierarchyPathOverride?: string | null,
  ) => {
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
          hierarchyPath: hierarchyPathOverride ?? activeSectionEntry?.hierarchyPath ?? null,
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
      selectStepWithUrl(orderedStepIds[nextIdx], false);
    }
  };

  const goConcept = (delta: number) => {
    const nextIdx = activeConceptIndex + delta;
    if (nextIdx >= 0 && nextIdx < orderedConceptIds.length) {
      selectConceptWithUrl(orderedConceptIds[nextIdx]);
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

  const gridStyle: CSSProperties | undefined = navOpen
    ? ({ '--workspace-nav-width': `${navWidth}px` } as CSSProperties)
    : undefined;

  const isAssessmentActive = activeStepId === ASSESSMENT_STEP_ID && Boolean(currentLevelData.assessment);
  const allActiveSubsectionsExpanded =
    Boolean(activeConcept) &&
    activeConcept!.sections.every((sec) => !collapsedSubsectionIds.has(sec.id));
  const allActiveSubsectionsCollapsed =
    Boolean(activeConcept) &&
    activeConcept!.sections.every((sec) => collapsedSubsectionIds.has(sec.id));

  const prevConceptId = activeConceptIndex > 0 ? orderedConceptIds[activeConceptIndex - 1] : null;
  const nextConceptId =
    activeConceptIndex >= 0 && activeConceptIndex < orderedConceptIds.length - 1
      ? orderedConceptIds[activeConceptIndex + 1]
      : null;
  const prevConceptTitle =
    prevConceptId === ASSESSMENT_STEP_ID
      ? 'Final Assessment'
      : conceptGroups.find((g) => g.id === prevConceptId)?.title ?? null;
  const nextConceptTitle =
    nextConceptId === ASSESSMENT_STEP_ID
      ? 'Final Assessment'
      : conceptGroups.find((g) => g.id === nextConceptId)?.title ?? null;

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
            aria-label={navOpen ? 'Hide navigation panel' : 'Show navigation panel'}
            aria-expanded={navOpen}
            title={navOpen ? 'Hide navigation' : 'Show navigation'}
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

      <div
        ref={workspaceGridRef}
        className={`workspace-grid ${navOpen ? '' : 'nav-collapsed'} ${isResizing ? 'is-resizing' : ''}`}
        style={gridStyle}
      >
        {navOpen ? (
          <>
            <div
              className="nav-backdrop"
              aria-hidden="true"
              onClick={() => setNavOpen(false)}
            />
            <aside className="section-nav-panel card-surface" aria-label={isHierarchicalLevel ? 'Chapters and concepts' : 'Lesson sections'}>
              <div className="section-nav-top">
                <span>{isHierarchicalLevel ? 'Chapters & Concepts' : 'Sections'}</span>
                <div className="section-nav-top-actions">
                  <span className="tabular-nums">{completionPct}%</span>
                  <button
                    type="button"
                    className="nav-reset-btn"
                    onClick={handleResetLayout}
                    title="Reset navigation panel width to default"
                  >
                    <RotateCcw size={11} />
                    Reset Layout
                  </button>
                  <button
                    type="button"
                    className="nav-mobile-close"
                    onClick={() => setNavOpen(false)}
                    aria-label="Close navigation drawer"
                  >
                    <X size={15} />
                  </button>
                </div>
              </div>
              <ProgressBar value={completionPct} tone="lavender" size="sm" label="Overall level progress" />
              {isHierarchicalLevel ? (
                <HierarchyNavTree
                  directSections={currentLevelData.sections}
                  chapters={currentLevelData.chapters}
                  activeConceptId={activeConceptId}
                  activeSectionId={activeStepId}
                  completedIds={completedIds}
                  expandedIds={expandedNodeIds}
                  expandedSectionListIds={expandedSectionListIds}
                  onToggleNode={(nodeId) => {
                    setExpandedNodeIds((prev) => {
                      const next = new Set(prev);
                      if (next.has(nodeId)) next.delete(nodeId);
                      else next.add(nodeId);
                      return next;
                    });
                  }}
                  onToggleSectionList={(conceptId) => {
                    setExpandedSectionListIds((prev) => {
                      const next = new Set(prev);
                      if (next.has(conceptId)) next.delete(conceptId);
                      else next.add(conceptId);
                      return next;
                    });
                  }}
                  onSelectConcept={selectConceptWithUrl}
                  onSelectSection={(sectionId) => {
                    selectStepWithUrl(sectionId, true);
                  }}
                  onExpandAll={() => setExpandedNodeIds(new Set(allHierarchyNodeIds))}
                  onCollapseAll={() => {
                    setExpandedNodeIds(new Set());
                    setExpandedSectionListIds(new Set());
                  }}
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

            <div
              role="separator"
              aria-orientation="vertical"
              aria-label="Resize navigation panel"
              aria-valuemin={MIN_NAV_WIDTH}
              aria-valuemax={MAX_NAV_WIDTH}
              aria-valuenow={navWidth}
              tabIndex={0}
              className="workspace-resizer"
              onPointerDown={handleResizerPointerDown}
              onKeyDown={handleResizerKeyDown}
              title="Drag to resize navigation panel (or use Left/Right arrow keys)"
            >
              <span className="workspace-resizer-bar" aria-hidden="true" />
            </div>
          </>
        ) : null}

        <div className="reading-column">
          <article className="reading-card card-surface">
            <div className="reading-inner" ref={readingContentRef}>
              {isAssessmentActive && currentLevelData.assessment ? (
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
              ) : isHierarchicalLevel && activeConcept ? (
                <>
                  <div className="concept-header">
                    <div className="concept-header-top">
                      <div className="concept-header-info">
                        {activeConcept.hierarchyPath ? (
                          <div className="hierarchy-reading-path" aria-label="Concept hierarchy path">
                            {activeConcept.hierarchyPath}
                          </div>
                        ) : null}
                        <div className="concept-header-meta">
                          <span className="badge badge-neutral">
                            Concept {Math.max(1, activeConceptIndex + 1)} of {conceptGroups.length}
                          </span>
                          <span className="badge badge-lavender">
                            {activeConcept.sections.length} section{activeConcept.sections.length === 1 ? '' : 's'}
                          </span>
                          {highlightQuery ? (
                            <button
                              type="button"
                              className="badge badge-amber search-match-pill"
                              onClick={handleDismissSearchHighlight}
                              title="Clear search highlight"
                              style={{ border: 'none', cursor: 'pointer' }}
                            >
                              Highlight: “{highlightQuery}” ×
                            </button>
                          ) : null}
                        </div>
                        <h2 className="concept-title">{activeConcept.title}</h2>
                        {activeConcept.description ? (
                          <p className="concept-description">{activeConcept.description}</p>
                        ) : null}
                      </div>
                    </div>

                    <div className="concept-toolbar">
                      {activeConceptProgress ? (
                        <div className="concept-progress-box">
                          <div className="concept-progress-label">
                            <span>Concept Progress</span>
                            <span className="tabular-nums">
                              {activeConceptProgress.completed} / {activeConceptProgress.total} ({activeConceptProgress.percent}%)
                            </span>
                          </div>
                          <ProgressBar
                            value={activeConceptProgress.percent}
                            tone={activeConceptProgress.percent === 100 ? 'mint' : 'lavender'}
                            size="sm"
                            label="Concept completion progress"
                          />
                        </div>
                      ) : null}

                      <div className="concept-collapse-controls">
                        <button
                          type="button"
                          className="btn btn-secondary btn-sm"
                          disabled={allActiveSubsectionsExpanded}
                          onClick={handleExpandAllSubsections}
                        >
                          Expand All
                        </button>
                        <button
                          type="button"
                          className="btn btn-secondary btn-sm"
                          disabled={allActiveSubsectionsCollapsed}
                          onClick={handleCollapseAllSubsections}
                        >
                          Collapse All
                        </button>
                      </div>
                    </div>

                    {activeConcept.sections.length > 1 ? (
                      <nav className="concept-jump-strip" aria-label="Jump to subsection">
                        <span className="concept-jump-label">Jump to:</span>
                        {activeConcept.sections.map((sec) => {
                          const isDone = completedIds.has(sec.id);
                          const isCurrent = activeStepId === sec.id;
                          return (
                            <button
                              key={sec.id}
                              type="button"
                              className={`concept-jump-pill ${isCurrent ? 'active' : ''} ${isDone ? 'done' : ''}`}
                              onClick={() => selectStepWithUrl(sec.id, true)}
                            >
                              {isDone ? <CheckCircle2 size={12} /> : null}
                              <span>{sec.title}</span>
                            </button>
                          );
                        })}
                      </nav>
                    ) : null}
                  </div>

                  <p className="stat-subtext" style={{ margin: '-0.35rem 0 0' }}>
                    Active learning time is estimated while this tab is visible and active (paused when hidden or idle). No keystrokes are recorded.
                  </p>

                  <div className="concept-sections-stack">
                    {activeConcept.sections.map((sec, sIdx) => {
                      const isExpanded = !collapsedSubsectionIds.has(sec.id);
                      const isDone = completedIds.has(sec.id);
                      const isBookmarked = Boolean(getSectionBookmark(sec.id));
                      const isTargeted = activeStepId === sec.id && (Boolean(highlightQuery) || pendingScrollSectionId === sec.id);

                      return (
                        <section
                          key={sec.id}
                          id={`sec-${sec.id}`}
                          className={`concept-subsection-card ${isExpanded ? 'is-open' : ''} ${isTargeted ? 'is-highlighted' : ''}`}
                        >
                          <div className="concept-subsection-header">
                            <button
                              type="button"
                              className="concept-subsection-toggle"
                              onClick={() => handleToggleSubsection(sec.id)}
                              aria-expanded={isExpanded}
                            >
                              <span className="concept-subsection-chevron" aria-hidden="true">
                                {isExpanded ? <ChevronDown size={16} /> : <ChevronRight size={16} />}
                              </span>
                              <span className={`concept-subsection-status ${isDone ? 'done' : ''}`} aria-hidden="true">
                                {isDone ? <CheckCircle2 size={13} /> : sIdx + 1}
                              </span>
                              <h3 className="concept-subsection-heading">
                                <HighlightedText text={sec.title} query={highlightQuery} />
                              </h3>
                            </button>

                            <div className="concept-subsection-actions">
                              <button
                                type="button"
                                className={`btn btn-sm ${isBookmarked ? 'btn-primary' : 'btn-secondary'}`}
                                disabled={bookmarkBusy}
                                onClick={() =>
                                  void handleToggleSectionBookmark(
                                    sec.id,
                                    sec.title,
                                    activeConcept.hierarchyPath,
                                  )
                                }
                                aria-label={isBookmarked ? `Remove bookmark for ${sec.title}` : `Bookmark ${sec.title}`}
                              >
                                <Bookmark size={13} fill={isBookmarked ? 'currentColor' : 'none'} />
                                {isBookmarked ? 'Saved' : 'Save'}
                              </button>

                              <button
                                type="button"
                                className={`btn btn-sm ${isDone ? 'btn-primary' : 'btn-secondary'}`}
                                onClick={() => void toggleSectionDone(sec.id)}
                              >
                                <CheckCircle2 size={13} />
                                {isDone ? 'Completed' : 'Mark complete'}
                              </button>
                            </div>
                          </div>

                          {isExpanded ? (
                            <div className="concept-subsection-body">
                              {sec.blocks.map((block) => (
                                <ContentBlockRenderer
                                  key={block.id}
                                  block={block}
                                  highlightQuery={highlightQuery}
                                />
                              ))}
                            </div>
                          ) : null}
                        </section>
                      );
                    })}
                  </div>
                </>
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

              {isHierarchicalLevel ? (
                <footer className="step-footer">
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={activeConceptIndex <= 0}
                    onClick={() => goConcept(-1)}
                    title={prevConceptTitle ?? undefined}
                  >
                    <ArrowLeft size={15} /> Previous Concept
                  </button>

                  <span className="stat-subtext">
                    {isAssessmentActive
                      ? `Final Assessment (${orderedConceptIds.length} of ${orderedConceptIds.length})`
                      : `Concept ${Math.max(1, activeConceptIndex + 1)} of ${Math.max(1, conceptGroups.length)}`}
                  </span>

                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={activeConceptIndex < 0 || activeConceptIndex >= orderedConceptIds.length - 1}
                    onClick={() => goConcept(1)}
                    title={nextConceptTitle ?? undefined}
                  >
                    {nextConceptId === ASSESSMENT_STEP_ID ? 'Final Assessment' : 'Next Concept'} <ArrowRight size={15} />
                  </button>
                </footer>
              ) : (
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
              )}

              {lesson.sources.length > 0 ? (
                <details
                  className="card-surface"
                  style={{ marginTop: '0.5rem', padding: '0.85rem 1rem', borderRadius: 'var(--radius-md)' }}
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
