import { useCallback, useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import {
  Award,
  CheckCircle2,
  ClipboardCheck,
  Clock,
  StickyNote,
  Trash2,
  TrendingUp,
} from 'lucide-react';
import {
  completeRevision,
  deleteNote,
  fetchAchievements,
  fetchAssessmentHistory,
  fetchMyProgress,
  fetchNotes,
  fetchRevisions,
  updateNote,
} from '../../lib/api';
import type {
  AchievementItem,
  AssessmentAttemptSummary,
  PagedResponse,
  PersonalNoteItem,
  RevisionListResponse,
  TopicProgressSummary,
} from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, LoadingState, Toast } from '../../components/SharedUI';
import { AssessmentHistoryView } from '../assessments/AssessmentHistoryView';
import './my-learning.css';

const TABS = [
  { id: 'progress', label: 'Learning Progress' },
  { id: 'revisions', label: 'Revision Queue' },
  { id: 'notes', label: 'Personal Notes' },
  { id: 'assessments', label: 'Assessment History' },
  { id: 'achievements', label: 'Achievements' },
] as const;

type TabId = (typeof TABS)[number]['id'];

export function MyLearningPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const initialTab = searchParams.get('tab') as TabId | null;
  const [activeTab, setActiveTab] = useState<TabId>(
    TABS.some((t) => t.id === initialTab) && initialTab ? initialTab : 'progress',
  );
  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const [progressItems, setProgressItems] = useState<TopicProgressSummary[]>([]);
  const [revisions, setRevisions] = useState<RevisionListResponse | null>(null);
  const [notes, setNotes] = useState<PersonalNoteItem[]>([]);
  const [editingNoteId, setEditingNoteId] = useState<string | null>(null);
  const [editingNoteText, setEditingNoteText] = useState('');
  const [assessments, setAssessments] = useState<PagedResponse<AssessmentAttemptSummary> | null>(null);
  const [achievements, setAchievements] = useState<AchievementItem[]>([]);

  const loadActiveTab = useCallback(async (tab: TabId, signal?: AbortSignal) => {
    setLoading(true);
    try {
      switch (tab) {
        case 'progress':
          setProgressItems(await fetchMyProgress(signal));
          break;
        case 'revisions':
          setRevisions(await fetchRevisions(signal));
          break;
        case 'notes':
          setNotes(await fetchNotes(undefined, signal));
          break;
        case 'assessments':
          setAssessments(await fetchAssessmentHistory(1, 30, signal));
          break;
        case 'achievements':
          setAchievements(await fetchAchievements(signal));
          break;
      }
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Unable to load learning data.');
      }
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void loadActiveTab(activeTab, controller.signal);
    return () => controller.abort();
  }, [activeTab, loadActiveTab]);

  const handleTab = (id: TabId) => {
    setActiveTab(id);
    setSearchParams({ tab: id });
  };

  const handleCompleteRevision = async (id: string, rating: 'again' | 'hard' | 'good' | 'easy') => {
    try {
      const res = await completeRevision(id, rating);
      setToastMsg(
        `Revision completed! Next due in ${res.intervalDays} day${res.intervalDays === 1 ? '' : 's'}${res.xpAwarded > 0 ? ` (+${res.xpAwarded} XP)` : ''}.`,
      );
      setRevisions(await fetchRevisions());
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to complete revision.');
    }
  };

  const handleSaveNoteEdit = async (noteId: string) => {
    if (!editingNoteText.trim()) return;
    try {
      const updated = await updateNote(noteId, editingNoteText.trim());
      setNotes((prev) => prev.map((n) => (n.id === noteId ? updated : n)));
      setEditingNoteId(null);
      setEditingNoteText('');
      setToastMsg('Note updated.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update note.');
    }
  };

  const handleDeleteNote = async (noteId: string) => {
    try {
      await deleteNote(noteId);
      setNotes((prev) => prev.filter((n) => n.id !== noteId));
      setToastMsg('Note deleted.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to delete note.');
    }
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>My Learning</h1>
          <p className="page-subtitle">
            Personal progress, revisions, notes, assessments, and achievements.
          </p>
        </div>
      </header>

      <div className="tabs-bar" role="tablist" aria-label="My Learning sections">
        {TABS.map((tab) => (
          <button
            key={tab.id}
            type="button"
            role="tab"
            aria-selected={activeTab === tab.id}
            className={`tab-btn ${activeTab === tab.id ? 'active' : ''}`}
            onClick={() => handleTab(tab.id)}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {loading ? (
        <section className="bento-card">
          <LoadingState label="Loading..." />
        </section>
      ) : null}

      {!loading && activeTab === 'progress' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Learning Progress</h2>
            <span className="badge badge-neutral">{progressItems.length} record{progressItems.length === 1 ? '' : 's'}</span>
          </div>
          {progressItems.length === 0 ? (
            <EmptyState
              icon={<TrendingUp size={22} />}
              title="No learning progress recorded yet"
              description="Open a published lesson in the Library, complete sections, and pass assessments to track your progress."
              action={<Link to="/library" className="btn btn-primary">Browse Library</Link>}
            />
          ) : (
            <div className="revision-list">
              {progressItems.map((item) => {
                const isUniv = Boolean(item.isUniversal || !item.difficultyLevel);
                const totalSecs = item.totalSections ?? 0;
                const doneSecs = item.completedSections ?? 0;
                const pct =
                  totalSecs > 0
                    ? (item.progressPercent ?? Math.round((doneSecs / totalSecs) * 100))
                    : item.status === 'Completed' || item.isMastered
                      ? 100
                      : 0;
                const openUrl =
                  !isUniv && item.difficultyLevel
                    ? `/workspace/${item.topicId}?level=${encodeURIComponent(item.difficultyLevel)}`
                    : `/workspace/${item.topicId}`;

                return (
                  <div
                    key={`${item.topicId}-${item.difficultyLevel}`}
                    className="revision-item"
                    style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.5rem' }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
                      <div className="revision-info">
                        <strong>{item.topicTitle}</strong>
                        <span>
                          {!isUniv && item.difficultyLevel ? `${item.difficultyLevel} · ` : ''}Rev {item.lessonRevision}
                          {item.trackName ? ` · ${item.trackName}` : ''}
                          {totalSecs > 0 ? ` · ${doneSecs} of ${totalSecs} section${totalSecs === 1 ? '' : 's'}` : ''}
                        </span>
                      </div>
                      <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center' }}>
                        {item.isMastered ? <span className="badge badge-success">Mastered</span> : null}
                        <span className={`badge ${item.status === 'Completed' ? 'badge-success' : 'badge-peach'}`}>
                          {item.status}
                        </span>
                        <Link to={openUrl} className="badge badge-lavender">
                          Open
                        </Link>
                      </div>
                    </div>
                    {totalSecs > 0 ? (
                      <div>
                        <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.76rem', marginBottom: '0.25rem', color: 'var(--color-text-secondary)' }}>
                          <span>{doneSecs} / {totalSecs} sections</span>
                          <span className="tabular-nums">{pct}%</span>
                        </div>
                        <ProgressBar value={pct} tone={pct === 100 ? 'success' : 'mint'} size="sm" label="Topic section progress" />
                      </div>
                    ) : null}
                  </div>
                );
              })}
            </div>
          )}
        </section>
      ) : null}

      {!loading && activeTab === 'revisions' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Revision Queue</h2>
            {revisions ? (
              <span className="badge badge-lavender">
                {revisions.overdueCount} overdue · {revisions.dueCount} due · {revisions.upcomingCount} upcoming
              </span>
            ) : null}
          </div>
          {!revisions || revisions.items.length === 0 ? (
            <EmptyState
              icon={<Clock size={22} />}
              title="No revisions scheduled"
              description="Pass a lesson assessment to automatically create a spaced repetition schedule."
            />
          ) : (
            <div className="revision-list">
              {revisions.items.map((rev) => (
                <div key={rev.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.5rem' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
                    <div className="revision-info">
                      <strong>{rev.topicTitle}</strong>
                      <span>
                        {rev.difficultyLevel ? `${rev.difficultyLevel} · ` : ''}Interval: {rev.intervalDays}d · Due:{' '}
                        {new Date(rev.dueAtUtc).toLocaleDateString()}
                      </span>
                    </div>
                    <span className={`badge ${rev.status === 'overdue' ? 'badge-danger' : rev.status === 'due' ? 'badge-peach' : 'badge-neutral'}`}>
                      {rev.status === 'overdue' ? 'Overdue' : rev.status === 'due' ? 'Due Today' : 'Upcoming'}
                    </span>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', alignItems: 'center' }}>
                    <Link
                      to={
                        rev.difficultyLevel
                          ? `/workspace/${rev.topicId}?level=${encodeURIComponent(rev.difficultyLevel)}`
                          : `/workspace/${rev.topicId}`
                      }
                      className="btn btn-secondary"
                    >
                      Review Lesson
                    </Link>
                    <button type="button" className="btn btn-secondary" onClick={() => void handleCompleteRevision(rev.id, 'again')}>
                      Again (1d)
                    </button>
                    <button type="button" className="btn btn-secondary" onClick={() => void handleCompleteRevision(rev.id, 'hard')}>
                      Hard
                    </button>
                    <button type="button" className="btn btn-primary" onClick={() => void handleCompleteRevision(rev.id, 'good')}>
                      Good (+20 XP)
                    </button>
                    <button type="button" className="btn btn-secondary" onClick={() => void handleCompleteRevision(rev.id, 'easy')}>
                      Easy
                    </button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </section>
      ) : null}

      {!loading && activeTab === 'notes' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Personal Notes</h2>
            <span className="badge badge-neutral">{notes.length} synced</span>
          </div>
          {notes.length === 0 ? (
            <EmptyState
              icon={<StickyNote size={20} />}
              title="No notes saved yet"
              description="Open the Notes panel in any published lesson inside the Learning Workspace to save private notes."
              action={<Link to="/library" className="btn btn-primary">Browse Library</Link>}
            />
          ) : (
            <div className="revision-list">
              {notes.map((entry) => (
                <div key={entry.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.45rem' }}>
                  {editingNoteId === entry.id ? (
                    <>
                      <textarea
                        className="input-field"
                        rows={3}
                        value={editingNoteText}
                        onChange={(e) => setEditingNoteText(e.target.value)}
                      />
                      <div style={{ display: 'flex', gap: '0.4rem', justifyContent: 'flex-end' }}>
                        <button type="button" className="btn btn-secondary" onClick={() => setEditingNoteId(null)}>
                          Cancel
                        </button>
                        <button type="button" className="btn btn-primary" onClick={() => void handleSaveNoteEdit(entry.id)}>
                          Save
                        </button>
                      </div>
                    </>
                  ) : (
                    <>
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: '0.5rem' }}>
                        <div>
                          <strong>{entry.topicTitle}</strong>
                          <span className="stat-subtext" style={{ marginLeft: '0.5rem' }}>
                            {entry.sectionId ? `Section: ${entry.sectionId} · ` : ''}
                            {new Date(entry.updatedAtUtc).toLocaleString()}
                          </span>
                        </div>
                        <div style={{ display: 'flex', gap: '0.35rem' }}>
                          <Link to={`/workspace/${entry.topicId}`} className="badge badge-lavender">
                            Open Lesson
                          </Link>
                          <button
                            type="button"
                            className="btn btn-ghost"
                            onClick={() => {
                              setEditingNoteId(entry.id);
                              setEditingNoteText(entry.content);
                            }}
                          >
                            Edit
                          </button>
                          <button
                            type="button"
                            className="btn btn-ghost"
                            aria-label="Delete note"
                            onClick={() => void handleDeleteNote(entry.id)}
                          >
                            <Trash2 size={14} />
                          </button>
                        </div>
                      </div>
                      <span style={{ whiteSpace: 'pre-wrap' }}>{entry.content}</span>
                    </>
                  )}
                </div>
              ))}
            </div>
          )}
        </section>
      ) : null}

      {!loading && activeTab === 'assessments' ? (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1.25rem' }}>
          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Independent Assessments (By Subject)</h2>
              <Link to="/assessments" className="badge badge-lavender">
                Open Assessments
              </Link>
            </div>
            <AssessmentHistoryView onToast={(m) => setToastMsg(m)} />
          </section>

          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Knowledge Library Lesson Assessments</h2>
              <span className="badge badge-neutral">
                {assessments ? `${assessments.totalCount} attempt${assessments.totalCount === 1 ? '' : 's'}` : '0'}
              </span>
            </div>
            {!assessments || assessments.items.length === 0 ? (
              <EmptyState
                icon={<ClipboardCheck size={22} />}
                title="No lesson assessment attempts yet"
                description="Submit an assessment inside a published lesson to see your history here."
              />
            ) : (
              <div className="revision-list">
                {assessments.items.map((a) => (
                  <div key={a.id} className="revision-item">
                    <div className="revision-info">
                      <strong>{a.topicTitle}</strong>
                      <span>
                        {a.difficultyLevel ? `${a.difficultyLevel} · ` : ''}Rev {a.lessonRevision} · {a.correctCount}/{a.totalCount} ·{' '}
                        {new Date(a.submittedAtUtc).toLocaleString()}
                      </span>
                    </div>
                    <span className={`badge ${a.passed ? 'badge-success' : 'badge-danger'}`}>
                      {a.scorePercent}% · {a.passed ? 'Passed' : 'Failed'}
                    </span>
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>
      ) : null}

      {!loading && activeTab === 'achievements' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Achievements</h2>
            <span className="badge badge-lavender">
              {achievements.filter((a) => a.unlocked).length} / {achievements.length} unlocked
            </span>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(260px, 1fr))', gap: '0.75rem' }}>
            {achievements.map((ach) => (
              <div key={ach.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.5rem' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                  <strong style={{ display: 'flex', alignItems: 'center', gap: '0.4rem' }}>
                    {ach.unlocked ? <CheckCircle2 size={16} /> : <Award size={16} style={{ opacity: 0.5 }} />}
                    {ach.title}
                  </strong>
                  <span className={`badge ${ach.unlocked ? 'badge-success' : 'badge-neutral'}`}>
                    {ach.unlocked ? 'Unlocked' : `${ach.progress}/${ach.target}`}
                  </span>
                </div>
                <span className="stat-subtext">{ach.description}</span>
                <ProgressBar
                  value={ach.target > 0 ? Math.round((ach.progress / ach.target) * 100) : 0}
                  tone={ach.unlocked ? 'success' : 'lavender'}
                  size="sm"
                />
              </div>
            ))}
          </div>
        </section>
      ) : null}

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
