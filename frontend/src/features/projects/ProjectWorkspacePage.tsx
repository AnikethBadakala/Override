import { useCallback, useEffect, useMemo, useState, type CSSProperties } from 'react';
import { Link, useParams } from 'react-router-dom';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import rehypeSanitize from 'rehype-sanitize';
import {
  ArrowLeft,
  ArrowRight,
  Bookmark,
  CheckCircle2,
  ChevronRight,
  Clock,
  Copy,
  Download,
  FolderGit2,
  Info,
  Lightbulb,
  RotateCcw,
} from 'lucide-react';
import {
  addProjectBookmark,
  fetchProjectDetail,
  getPackageDownloadUrl,
  removeProjectBookmark,
  selectProjectLanguage,
  toggleProjectTask,
} from './projectApi';
import type {
  ProjectContentBlock,
  ProjectDetailResponse,
  ProjectLanguage,
  ProjectPrerequisiteGroup,
} from './projectTypes';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, ErrorState, LoadingState, Modal, Toast } from '../../components/SharedUI';
import { MermaidDiagram } from '../../components/workspace/MermaidDiagram';
import { useResizableNavWidth } from '../../lib/useResizableNavWidth';

const PROJECT_NAV_STORAGE_KEY = 'override:project-workspace:nav-width';
const PROJECT_DEFAULT_NAV_WIDTH = 320;
const PROJECT_MIN_NAV_WIDTH = 260;
const PROJECT_MAX_NAV_WIDTH = 560;

/** Mirrors backend ProjectHeadingNormalizer for defense in depth on display. */
function normalizeProjectHeading(rawTitle: string): string {
  const original = rawTitle.trim();
  if (!original) return '';
  let current = original;
  for (let i = 0; i < 5; i += 1) {
    const next = current
      .replace(/^\s*\d+(?:\.\d+)*[.)]\s+/, '')
      .replace(/^\s*(?:milestone|task|step)\s+\d+(?:\.\d+)*\s*(?:[—–:-]\s*|\s+)/i, '')
      .trimStart();
    if (next === current) break;
    if (!next) return original;
    current = next;
  }
  return current || original;
}

const LANG_LABELS: Record<ProjectLanguage, string> = {
  dotnet: 'C# / .NET',
  python: 'Python',
};

function ProjectBlockView({ block }: { block: ProjectContentBlock }) {
  const [showHints, setShowHints] = useState(false);
  const [showSolution, setShowSolution] = useState(false);
  const [copied, setCopied] = useState(false);

  const handleCopy = (text: string) => {
    void navigator.clipboard.writeText(text).then(() => {
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1500);
    });
  };

  switch (block.type) {
    case 'markdown':
    case 'note':
      return (
        <div className="lesson-markdown" style={{ lineHeight: 1.65 }}>
          <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
            {block.markdown ?? block.content ?? ''}
          </ReactMarkdown>
        </div>
      );
    case 'code': {
      const code = block.code ?? block.content ?? '';
      return (
        <div className="code-block-card">
          <div className="code-block-header">
            <span>{block.fileName || block.title || block.language || 'Code'}</span>
            <button type="button" className="btn btn-ghost" onClick={() => handleCopy(code)}>
              <Copy size={13} /> {copied ? 'Copied' : 'Copy'}
            </button>
          </div>
          <pre><code>{code}</code></pre>
        </div>
      );
    }
    case 'mermaid':
      return <MermaidDiagram diagram={block.mermaid ?? block.code ?? block.content ?? ''} description={block.caption ?? block.title ?? 'Architecture diagram'} />;
    case 'expectedOutput':
      return (
        <div className="card-surface" style={{ padding: '0.85rem', borderRadius: 'var(--radius-md)', borderLeft: '3px solid var(--color-mint)' }}>
          <strong style={{ fontSize: '0.84rem', display: 'block', marginBottom: '0.35rem' }}>
            {block.title || 'Expected Output'}
          </strong>
          <pre style={{ margin: 0, whiteSpace: 'pre-wrap', fontSize: '0.84rem' }}>{block.expectedOutput ?? block.content ?? ''}</pre>
        </div>
      );
    case 'callout':
      return (
        <div className="card-surface" style={{ padding: '0.85rem 1rem', borderRadius: 'var(--radius-md)', borderLeft: '3px solid var(--color-lavender)' }}>
          {block.title ? <strong style={{ display: 'block', marginBottom: '0.25rem' }}>{block.title}</strong> : null}
          <div style={{ fontSize: '0.9rem' }}>
            <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
              {block.content ?? block.markdown ?? ''}
            </ReactMarkdown>
          </div>
        </div>
      );
    case 'table':
      return (
        <div className="data-table-wrap">
          <table className="data-table">
            {block.headers && block.headers.length > 0 ? (
              <thead>
                <tr>
                  {block.headers.map((h, i) => <th key={i}>{h}</th>)}
                </tr>
              </thead>
            ) : null}
            <tbody>
              {(block.rows ?? []).map((row, ri) => (
                <tr key={ri}>
                  {row.map((cell, ci) => <td key={ci}>{cell}</td>)}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      );
    case 'checklist':
      return (
        <ul style={{ margin: 0, paddingLeft: '1.2rem', display: 'grid', gap: '0.3rem', fontSize: '0.9rem' }}>
          {(block.items ?? []).map((item, i) => <li key={i}>{item}</li>)}
        </ul>
      );
    case 'challenge':
      return (
        <div className="card-surface" style={{ padding: '1rem', borderRadius: 'var(--radius-md)', border: '1px solid var(--color-lavender)' }}>
          <h4 style={{ margin: '0 0 0.4rem', display: 'flex', alignItems: 'center', gap: '0.4rem' }}>
            <Lightbulb size={16} style={{ color: 'var(--color-amber)' }} />
            {block.title || 'Independent Challenge'}
          </h4>
          {block.problem ? <p style={{ fontSize: '0.9rem' }}>{block.problem}</p> : null}
          {block.requirements && block.requirements.length > 0 ? (
            <>
              <strong style={{ fontSize: '0.84rem' }}>Requirements:</strong>
              <ul style={{ marginTop: '0.25rem' }}>
                {block.requirements.map((r, i) => <li key={i}>{r}</li>)}
              </ul>
            </>
          ) : null}
          {block.constraints && block.constraints.length > 0 ? (
            <>
              <strong style={{ fontSize: '0.84rem' }}>Constraints:</strong>
              <ul style={{ marginTop: '0.25rem' }}>
                {block.constraints.map((c, i) => <li key={i}>{c}</li>)}
              </ul>
            </>
          ) : null}
          <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', marginTop: '0.5rem' }}>
            {block.hints && block.hints.length > 0 ? (
              <button type="button" className="btn btn-secondary" onClick={() => setShowHints((v) => !v)}>
                {showHints ? 'Hide Hints' : 'Reveal Hints'}
              </button>
            ) : null}
            {block.solution ? (
              <button type="button" className="btn btn-secondary" onClick={() => setShowSolution((v) => !v)}>
                {showSolution ? 'Hide Reference Solution' : 'Reveal Reference Solution'}
              </button>
            ) : null}
          </div>
          {showHints && block.hints ? (
            <ul style={{ marginTop: '0.6rem', fontSize: '0.88rem' }}>
              {block.hints.map((h, i) => <li key={i}>{h}</li>)}
            </ul>
          ) : null}
          {showSolution && block.solution ? (
            <div style={{ marginTop: '0.6rem', paddingTop: '0.6rem', borderTop: '1px solid var(--color-border)' }}>
              <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
                {block.solution}
              </ReactMarkdown>
            </div>
          ) : null}
        </div>
      );
    default:
      return null;
  }
}

function PrerequisiteGroupList({ groups }: { groups: ProjectPrerequisiteGroup[] }) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.6rem' }}>
      {groups.map((grp) => (
        <details
          key={grp.id}
          className="card-surface"
          style={{ padding: '0.65rem 0.9rem', borderRadius: 'var(--radius-md)' }}
        >
          <summary style={{ cursor: 'pointer', fontWeight: 600, fontSize: '0.9rem' }}>
            {grp.title} ({grp.concepts.length})
          </summary>
          <ul style={{ margin: '0.6rem 0 0', paddingLeft: '1.1rem', display: 'grid', gap: '0.5rem', fontSize: '0.86rem' }}>
            {grp.concepts.map((c, idx) => (
              <li key={`${c.name}-${idx}`}>
                <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center', flexWrap: 'wrap' }}>
                  <strong>{c.name}</strong>
                  {c.essential ? <span className="badge badge-peach" style={{ fontSize: '0.7rem' }}>Essential</span> : <span className="badge badge-neutral" style={{ fontSize: '0.7rem' }}>Recommended</span>}
                  {c.level ? <span className="stat-subtext">{c.level}</span> : null}
                </div>
                <div style={{ color: 'var(--color-text-secondary)', marginTop: '0.15rem' }}>{c.summary}</div>
                {c.whyItMatters ? (
                  <div className="stat-subtext" style={{ marginTop: '0.1rem' }}>Why it matters: {c.whyItMatters}</div>
                ) : null}
              </li>
            ))}
          </ul>
        </details>
      ))}
    </div>
  );
}

export function ProjectWorkspacePage() {
  const { projectId } = useParams();
  const [data, setData] = useState<ProjectDetailResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  const [selectedLang, setSelectedLang] = useState<ProjectLanguage>('dotnet');
  const [needsLangChoice, setNeedsLangChoice] = useState(false);
  const [switchConfirmTarget, setSwitchConfirmTarget] = useState<ProjectLanguage | null>(null);
  const [activeMilestoneIdx, setActiveMilestoneIdx] = useState(0);
  const [completedTaskIds, setCompletedTaskIds] = useState<Set<string>>(new Set());
  const [busyTaskId, setBusyTaskId] = useState<string | null>(null);
  const [bookmarkBusy, setBookmarkBusy] = useState(false);

  const {
    navWidth,
    minWidth,
    maxWidth,
    isResizing,
    handleResizerPointerDown,
    handleResizerKeyDown,
    resetWidth,
  } = useResizableNavWidth({
    storageKey: PROJECT_NAV_STORAGE_KEY,
    defaultWidth: PROJECT_DEFAULT_NAV_WIDTH,
    minWidth: PROJECT_MIN_NAV_WIDTH,
    maxWidth: PROJECT_MAX_NAV_WIDTH,
  });

  const handleResetLayout = useCallback(() => {
    resetWidth();
    setToastMsg('Navigation panel width reset to default.');
  }, [resetWidth]);

  const loadProject = useCallback(async (signal?: AbortSignal) => {
    if (!projectId) return;
    setLoading(true);
    setError(null);
    try {
      const detail = await fetchProjectDetail(projectId, signal);
      setData(detail);
      if (detail.enrollment) {
        const lang = detail.enrollment.selectedLanguage;
        setSelectedLang(lang);
        setCompletedTaskIds(new Set(detail.completedTaskIdsByLanguage[lang] ?? []));
        setNeedsLangChoice(false);
      } else {
        setNeedsLangChoice(true);
      }
    } catch (err) {
      if (!signal?.aborted) {
        setError(err instanceof Error ? err.message : 'Unable to load project.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [projectId]);

  useEffect(() => {
    const controller = new AbortController();
    void loadProject(controller.signal);
    return () => controller.abort();
  }, [loadProject]);

  const handleChooseLanguage = async (lang: ProjectLanguage, confirmSwitch = false) => {
    if (!data) return;
    try {
      await selectProjectLanguage(data.projectId, lang, confirmSwitch);
      setSelectedLang(lang);
      setCompletedTaskIds(new Set(data.completedTaskIdsByLanguage[lang] ?? []));
      setNeedsLangChoice(false);
      setSwitchConfirmTarget(null);
      setActiveMilestoneIdx(0);
      setToastMsg(`Selected ${LANG_LABELS[lang]} implementation track.`);
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Could not select language.';
      if (msg.toLowerCase().includes('confirm language switch')) {
        setSwitchConfirmTarget(lang);
      } else {
        setToastMsg(msg);
      }
    }
  };

  const handleToggleTask = async (taskId: string) => {
    if (!data || busyTaskId) return;
    const nextDone = !completedTaskIds.has(taskId);
    setBusyTaskId(taskId);
    setCompletedTaskIds((prev) => {
      const next = new Set(prev);
      if (nextDone) next.add(taskId);
      else next.delete(taskId);
      return next;
    });
    try {
      const res = await toggleProjectTask(data.projectId, taskId, selectedLang, nextDone);
      setData((prev) =>
        prev
          ? {
              ...prev,
              completedTaskIdsByLanguage: {
                ...prev.completedTaskIdsByLanguage,
                [selectedLang]: nextDone
                  ? Array.from(new Set([...(prev.completedTaskIdsByLanguage[selectedLang] ?? []), taskId]))
                  : (prev.completedTaskIdsByLanguage[selectedLang] ?? []).filter((id) => id !== taskId),
              },
            }
          : prev,
      );
      if (res.progressPercent >= 100 && nextDone) {
        setToastMsg('Congratulations! You marked all required tasks complete.');
      }
    } catch (err) {
      setCompletedTaskIds((prev) => {
        const next = new Set(prev);
        if (nextDone) next.delete(taskId);
        else next.add(taskId);
        return next;
      });
      setToastMsg(err instanceof Error ? err.message : 'Unable to save task progress.');
    } finally {
      setBusyTaskId(null);
    }
  };

  const handleToggleBookmark = async () => {
    if (!data || bookmarkBusy) return;
    setBookmarkBusy(true);
    try {
      if (data.isBookmarked) {
        await removeProjectBookmark(data.projectId);
        setData((prev) => (prev ? { ...prev, isBookmarked: false } : prev));
        setToastMsg('Project bookmark removed.');
      } else {
        await addProjectBookmark(data.projectId);
        setData((prev) => (prev ? { ...prev, isBookmarked: true } : prev));
        setToastMsg('Project bookmarked.');
      }
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update bookmark.');
    } finally {
      setBookmarkBusy(false);
    }
  };

  const milestones = useMemo(() => {
    if (!data) return [];
    return data.document.milestones.filter((m) => m.scope === 'common' || m.scope === selectedLang);
  }, [data, selectedLang]);

  const phaseGroups = useMemo(() => {
    const groups: Array<{ phase: string; items: Array<{ milestone: (typeof milestones)[number]; index: number }> }> = [];
    const indexByPhase = new Map<string, number>();
    milestones.forEach((m, index) => {
      const phase = (m.phase ?? '').trim() || 'Project Milestones';
      const existing = indexByPhase.get(phase);
      if (existing === undefined) {
        indexByPhase.set(phase, groups.length);
        groups.push({ phase, items: [{ milestone: m, index }] });
      } else {
        groups[existing].items.push({ milestone: m, index });
      }
    });
    return groups;
  }, [milestones]);

  const archivedHistoricalCount = data?.historicalArchivedTaskCounts?.[selectedLang] ?? 0;

  const progressStats = useMemo(() => {
    const requiredTasks = milestones.flatMap((m) =>
      m.tasks.filter((t) => (!t.scope || t.scope === 'common' || t.scope === selectedLang) && !t.optional),
    );
    const done = requiredTasks.filter((t) => completedTaskIds.has(t.id)).length;
    const pct = requiredTasks.length > 0 ? Math.round((done / requiredTasks.length) * 100) : 0;
    return { done, total: requiredTasks.length, pct };
  }, [milestones, selectedLang, completedTaskIds]);

  const prerequisiteGroups = useMemo(() => {
    if (!data) return [];
    return [
      ...(data.document.prerequisites.common ?? []),
      ...(selectedLang === 'dotnet' ? (data.document.prerequisites.dotnet ?? []) : (data.document.prerequisites.python ?? [])),
    ];
  }, [data, selectedLang]);

  const relevantPackages = useMemo(() => {
    if (!data) return [];
    return data.packages.filter(
      (pk) => pk.packageKind === 'resource' || pk.language === selectedLang,
    );
  }, [data, selectedLang]);

  if (loading) {
    return (
      <div className="workspace-page">
        <LoadingState label="Loading project workspace..." />
      </div>
    );
  }

  if (error || !data) {
    return (
      <div className="workspace-page">
        <ErrorState
          title="Project unavailable"
          message={error ?? 'This project could not be loaded.'}
          onRetry={() => void loadProject()}
        />
      </div>
    );
  }

  const activeMilestone = milestones[activeMilestoneIdx] ?? milestones[0] ?? null;
  const implGuide = data.document.implementations[selectedLang];

  return (
    <div className="workspace-page">
      <nav className="breadcrumbs" aria-label="Breadcrumb">
        <Link to="/projects">AI Project Lab</Link>
        <ChevronRight size={14} />
        <span>{data.categoryName}</span>
        <ChevronRight size={14} />
        <strong>{data.title}</strong>
      </nav>

      <header className="workspace-header card-surface">
        <div className="workspace-header-left">
          <div className="workspace-header-meta">
            <span className="badge badge-lavender">Rev {data.revision}</span>
            <span className="badge badge-neutral">{data.difficulty}</span>
            {data.hasZeroCostPath ? <span className="badge badge-success">Zero-Cost Path</span> : null}
            <span className="topic-meta-item">
              <Clock size={13} /> ~{data.estimatedHours}h
            </span>
          </div>
          <h1>{data.title}</h1>
          <p className="page-subtitle" style={{ marginTop: '0.25rem' }}>{data.shortDescription}</p>
        </div>

        <div className="workspace-header-actions">
          <div className="difficulty-selector" role="tablist" aria-label="Implementation language">
            {(['dotnet', 'python'] as ProjectLanguage[]).map((lang) => (
              <button
                key={lang}
                type="button"
                role="tab"
                aria-selected={selectedLang === lang}
                className={`difficulty-tab ${selectedLang === lang ? 'active' : ''}`}
                onClick={() => {
                  if (lang !== selectedLang) void handleChooseLanguage(lang, false);
                }}
              >
                {LANG_LABELS[lang]}
              </button>
            ))}
          </div>
          <button
            type="button"
            className={`btn btn-secondary btn-icon ${data.isBookmarked ? 'bookmarked' : ''}`}
            disabled={bookmarkBusy}
            onClick={() => void handleToggleBookmark()}
            aria-label={data.isBookmarked ? 'Remove bookmark' : 'Bookmark project'}
          >
            <Bookmark size={16} fill={data.isBookmarked ? 'currentColor' : 'none'} />
          </button>
        </div>
      </header>

      <div className="card-surface" style={{ padding: '0.85rem 1rem', borderRadius: 'var(--radius-md)', display: 'flex', gap: '0.75rem', alignItems: 'center', fontSize: '0.86rem' }}>
        <Info size={16} style={{ color: 'var(--color-lavender)', flexShrink: 0 }} />
        <span>
          <strong>Guide-Only Workspace:</strong> Complete all coding, testing, and deployment in your local environment.
          Check off tasks below as you finish them ({progressStats.done} / {progressStats.total} required tasks completed · {progressStats.pct}%).
          {archivedHistoricalCount > 0 ? ` (${archivedHistoricalCount} archived completion record(s) from prior revisions are preserved separately.)` : ''}
        </span>
      </div>

      {/* Mandatory Collapsible Prerequisites Section */}
      {prerequisiteGroups.length > 0 ? (
        <details className="card-surface" style={{ padding: '0.95rem 1.1rem', borderRadius: 'var(--radius-md)' }}>
          <summary style={{ cursor: 'pointer', fontWeight: 700, fontSize: '0.98rem' }}>
            Prerequisites — What You Should Know ({prerequisiteGroups.length} group{prerequisiteGroups.length === 1 ? '' : 's'})
          </summary>
          <p className="stat-subtext" style={{ margin: '0.4rem 0 0.75rem' }}>
            Advisory only — you can jump straight into any milestone at any time.
          </p>
          <PrerequisiteGroupList groups={prerequisiteGroups} />
        </details>
      ) : null}

      {/* Downloads & Resources Bar */}
      {relevantPackages.length > 0 ? (
        <section className="card-surface" style={{ padding: '0.95rem 1.1rem', borderRadius: 'var(--radius-md)' }}>
          <strong style={{ display: 'block', marginBottom: '0.55rem', fontSize: '0.92rem' }}>
            Source Code &amp; Supporting Downloads ({LANG_LABELS[selectedLang]})
          </strong>
          <div style={{ display: 'flex', gap: '0.55rem', flexWrap: 'wrap' }}>
            {relevantPackages.map((pk) => (
              <a
                key={pk.id}
                href={getPackageDownloadUrl(data.projectId, pk.id)}
                className="btn btn-secondary"
                download
                title={`SHA-256: ${pk.sha256Checksum}`}
              >
                <Download size={14} />
                {pk.packageKind === 'source' ? `${LANG_LABELS[selectedLang]} Reference ZIP` : pk.fileName}
                <span className="stat-subtext" style={{ marginLeft: '0.25rem' }}>
                  ({Math.max(1, Math.round(pk.sizeBytes / 1024))} KB)
                </span>
              </a>
            ))}
          </div>
        </section>
      ) : null}

      {/* Main Milestone Workspace — Resizable Navigation & Independent Scrolling */}
      <div
        className={`project-workspace-grid${isResizing ? ' is-resizing' : ''}`}
        style={{ '--project-nav-width': `${navWidth}px` } as CSSProperties}
      >
        <aside className="card-surface project-nav-panel" aria-label="Project navigation">
          <div className="project-nav-header">
            <div className="section-nav-top" style={{ marginBottom: '0.4rem' }}>
              <strong>Progress ({LANG_LABELS[selectedLang]})</strong>
              <div className="section-nav-top-actions">
                <span className="project-nav-pct">{progressStats.pct}%</span>
                <button
                  type="button"
                  className="nav-reset-btn"
                  onClick={handleResetLayout}
                  title="Reset navigation panel width to default"
                >
                  <RotateCcw size={11} /> Reset Layout
                </button>
              </div>
            </div>
            <ProgressBar value={progressStats.pct} />
          </div>
          <nav className="project-nav-list" aria-label="Project phases, milestones, and tasks">
            {phaseGroups.map((group) => (
              <div key={group.phase} className="project-nav-phase">
                <div className="project-nav-phase-label">{group.phase}</div>
                {group.items.map(({ milestone: m, index: idx }) => {
                  const visibleTasks = m.tasks.filter((t) => !t.scope || t.scope === 'common' || t.scope === selectedLang);
                  const req = visibleTasks.filter((t) => !t.optional);
                  const done = req.filter((t) => completedTaskIds.has(t.id)).length;
                  const isActive = idx === activeMilestoneIdx;
                  const displayMilestoneTitle = normalizeProjectHeading(m.title);
                  return (
                    <div key={m.id} className="project-nav-milestone-group">
                      <button
                        type="button"
                        onClick={() => setActiveMilestoneIdx(idx)}
                        className={`btn project-nav-milestone-btn ${isActive ? 'btn-primary' : 'btn-ghost'}`}
                        aria-current={isActive ? 'step' : undefined}
                      >
                        <span className="project-nav-item-text">
                          {idx + 1}. {displayMilestoneTitle}
                        </span>
                        <span className="project-nav-counter">
                          {done}/{req.length}
                        </span>
                      </button>
                      {isActive && visibleTasks.length > 0 ? (
                        <div className="project-nav-tasks">
                          {visibleTasks.map((task) => {
                            const tDone = completedTaskIds.has(task.id);
                            return (
                              <button
                                key={task.id}
                                type="button"
                                className={`project-nav-task-link ${tDone ? 'done' : ''}`}
                                onClick={() => {
                                  const el = document.getElementById(`ptask-${task.id}`);
                                  el?.scrollIntoView({ behavior: 'smooth', block: 'start' });
                                }}
                              >
                                <span className="project-nav-task-bullet">
                                  {tDone ? <CheckCircle2 size={12} /> : '•'}
                                </span>
                                <span className="project-nav-item-text">
                                  {normalizeProjectHeading(task.title)}
                                  {task.optional ? ' (Optional)' : ''}
                                </span>
                              </button>
                            );
                          })}
                        </div>
                      ) : null}
                    </div>
                  );
                })}
              </div>
            ))}
          </nav>
        </aside>

        <div
          className="workspace-resizer project-workspace-resizer"
          role="separator"
          aria-orientation="vertical"
          aria-label="Resize project navigation panel"
          aria-valuemin={minWidth}
          aria-valuemax={maxWidth}
          aria-valuenow={navWidth}
          tabIndex={0}
          onPointerDown={handleResizerPointerDown}
          onKeyDown={handleResizerKeyDown}
          onDoubleClick={handleResetLayout}
          title="Drag to resize navigation panel (double-click to reset)"
        >
          <span className="workspace-resizer-bar" aria-hidden="true" />
        </div>

        <article className="card-surface project-content-panel">
          {activeMilestone ? (
            <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
              <div>
                <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', marginBottom: '0.3rem' }}>
                  {activeMilestone.phase ? <span className="badge badge-lavender">{activeMilestone.phase}</span> : null}
                  <span className="badge badge-neutral">
                    {activeMilestone.scope === 'common' ? 'Shared' : LANG_LABELS[activeMilestone.scope]}
                  </span>
                  {activeMilestone.estimatedMinutes ? (
                    <span className="stat-subtext">~{activeMilestone.estimatedMinutes} min</span>
                  ) : null}
                </div>
                <h2 style={{ margin: 0 }}>{activeMilestoneIdx + 1}. {normalizeProjectHeading(activeMilestone.title)}</h2>
                {activeMilestone.summary ? (
                  <p className="page-subtitle" style={{ marginTop: '0.25rem' }}>{activeMilestone.summary}</p>
                ) : null}
              </div>

              {activeMilestoneIdx === 0 && implGuide?.environmentSetup ? (
                <details className="card-surface" style={{ padding: '0.8rem 1rem', borderRadius: 'var(--radius-md)' }}>
                  <summary style={{ cursor: 'pointer', fontWeight: 600 }}>
                    {LANG_LABELS[selectedLang]} Environment Setup Summary
                  </summary>
                  <div style={{ marginTop: '0.6rem', fontSize: '0.9rem' }}>
                    <ReactMarkdown remarkPlugins={[remarkGfm]} rehypePlugins={[rehypeSanitize]}>
                      {implGuide.environmentSetup}
                    </ReactMarkdown>
                  </div>
                </details>
              ) : null}

              {activeMilestone.tasks
                .filter((t) => !t.scope || t.scope === 'common' || t.scope === selectedLang)
                .map((task) => {
                  const done = completedTaskIds.has(task.id);
                  return (
                    <section
                      key={task.id}
                      id={`ptask-${task.id}`}
                      className="card-surface"
                      style={{
                        padding: '1rem',
                        borderRadius: 'var(--radius-md)',
                        border: done ? '1px solid var(--color-mint)' : '1px solid var(--color-border)',
                        display: 'flex',
                        flexDirection: 'column',
                        gap: '0.75rem',
                        scrollMarginTop: '1rem',
                      }}
                    >
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: '0.75rem', flexWrap: 'wrap' }}>
                        <div>
                          <h3 style={{ margin: 0, fontSize: '1.02rem' }}>
                            {normalizeProjectHeading(task.title)}{' '}
                            {task.optional ? <span className="badge badge-neutral" style={{ fontSize: '0.72rem' }}>Optional</span> : null}
                          </h3>
                          {task.summary ? <p className="stat-subtext" style={{ marginTop: '0.2rem' }}>{task.summary}</p> : null}
                        </div>
                        <button
                          type="button"
                          className={`btn ${done ? 'btn-primary' : 'btn-secondary'}`}
                          disabled={busyTaskId === task.id}
                          onClick={() => void handleToggleTask(task.id)}
                        >
                          <CheckCircle2 size={15} />
                          {done ? 'Completed' : 'Mark Complete'}
                        </button>
                      </div>

                      {(task.blocks ?? []).map((blk, bi) => (
                        <ProjectBlockView key={blk.id ?? `${task.id}-b-${bi}`} block={blk} />
                      ))}
                    </section>
                  );
                })}

              <footer className="step-footer">
                <button
                  type="button"
                  className="btn btn-secondary"
                  disabled={activeMilestoneIdx <= 0}
                  onClick={() => setActiveMilestoneIdx((i) => Math.max(0, i - 1))}
                >
                  <ArrowLeft size={15} /> Previous
                </button>
                <span className="stat-subtext">
                  Milestone {activeMilestoneIdx + 1} of {milestones.length}
                </span>
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={activeMilestoneIdx >= milestones.length - 1}
                  onClick={() => setActiveMilestoneIdx((i) => Math.min(milestones.length - 1, i + 1))}
                >
                  Next <ArrowRight size={15} />
                </button>
              </footer>
            </div>
          ) : (
            <EmptyState title="No milestones available" description="This project has no milestones for the selected language." />
          )}
        </article>
      </div>

      {/* Initial Language Selection Modal */}
      <Modal
        open={needsLangChoice}
        title="Choose Your Implementation Language"
        onClose={() => setNeedsLangChoice(false)}
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <p style={{ margin: 0, fontSize: '0.92rem' }}>
            Both tracks achieve the same core project objectives with React as the frontend where applicable.
            You only need to complete one track.
          </p>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem' }}>
            <button type="button" className="btn btn-primary" style={{ padding: '1rem', flexDirection: 'column', gap: '0.3rem' }} onClick={() => void handleChooseLanguage('dotnet', false)}>
              <FolderGit2 size={20} />
              <strong>C# / .NET</strong>
              <span style={{ fontSize: '0.78rem', opacity: 0.9 }}>ASP.NET Core · xUnit · React</span>
            </button>
            <button type="button" className="btn btn-secondary" style={{ padding: '1rem', flexDirection: 'column', gap: '0.3rem' }} onClick={() => void handleChooseLanguage('python', false)}>
              <FolderGit2 size={20} />
              <strong>Python</strong>
              <span style={{ fontSize: '0.78rem', opacity: 0.85 }}>FastAPI · pytest · React</span>
            </button>
          </div>
        </div>
      </Modal>

      {/* Language Switch Confirmation Modal */}
      <Modal
        open={Boolean(switchConfirmTarget)}
        title="Switch Implementation Language?"
        onClose={() => setSwitchConfirmTarget(null)}
      >
        {switchConfirmTarget ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}>
            <p style={{ margin: 0, fontSize: '0.92rem' }}>
              You already have saved progress on <strong>{LANG_LABELS[selectedLang]}</strong>.
              Switching to <strong>{LANG_LABELS[switchConfirmTarget]}</strong> will keep your previous progress stored separately.
            </p>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: '0.5rem' }}>
              <button type="button" className="btn btn-secondary" onClick={() => setSwitchConfirmTarget(null)}>Cancel</button>
              <button type="button" className="btn btn-primary" onClick={() => void handleChooseLanguage(switchConfirmTarget, true)}>
                Confirm Switch
              </button>
            </div>
          </div>
        ) : null}
      </Modal>

      {toastMsg ? <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} /> : null}
    </div>
  );
}
