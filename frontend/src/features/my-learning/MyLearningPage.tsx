import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import {
  Award,
  Bookmark,
  CheckCircle2,
  ClipboardCheck,
  Clock,
  Layers,
  Lightbulb,
  Plus,
  StickyNote,
  Trash2,
  TrendingUp,
} from 'lucide-react';
import {
  completeRevision,
  createSuggestion,
  deleteNote,
  enrollRoadmap,
  fetchAchievements,
  fetchAssessmentHistory,
  fetchBookmarks,
  fetchMyProgress,
  fetchMySuggestions,
  fetchNotes,
  fetchRevisions,
  fetchRoadmapDetail,
  fetchRoadmaps,
  leaveRoadmap,
  removeBookmark,
  updateNote,
} from '../../lib/api';
import type {
  AchievementItem,
  AssessmentAttemptSummary,
  BookmarkItem,
  PagedResponse,
  PersonalNoteItem,
  RevisionListResponse,
  RoadmapDetail,
  RoadmapSummary,
  TopicProgressSummary,
  TopicSuggestionItem,
} from '../../types';
import { ProgressBar } from '../../components/DashboardWidgets';
import { EmptyState, LoadingState, Modal, Toast } from '../../components/SharedUI';
import { AssessmentHistoryView } from '../assessments/AssessmentHistoryView';
import './my-learning.css';

const TABS = [
  { id: 'roadmaps', label: 'Active Roadmaps' },
  { id: 'progress', label: 'Learning Progress' },
  { id: 'revisions', label: 'Revision Queue' },
  { id: 'bookmarks', label: 'Bookmarks' },
  { id: 'notes', label: 'Personal Notes' },
  { id: 'assessments', label: 'Assessment History' },
  { id: 'achievements', label: 'Achievements' },
  { id: 'suggestions', label: 'Topic Suggestions' },
] as const;

type TabId = (typeof TABS)[number]['id'];

export function MyLearningPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const initialTab = searchParams.get('tab') as TabId | null;
  const [activeTab, setActiveTab] = useState<TabId>(
    TABS.some((t) => t.id === initialTab) && initialTab ? initialTab : 'roadmaps',
  );
  const [toastMsg, setToastMsg] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  // Tab data
  const [roadmaps, setRoadmaps] = useState<RoadmapSummary[]>([]);
  const [roadmapDetail, setRoadmapDetail] = useState<RoadmapDetail | null>(null);
  const [roadmapModalOpen, setRoadmapModalOpen] = useState(false);
  const [progressItems, setProgressItems] = useState<TopicProgressSummary[]>([]);
  const [revisions, setRevisions] = useState<RevisionListResponse | null>(null);
  const [bookmarks, setBookmarks] = useState<BookmarkItem[]>([]);
  const [notes, setNotes] = useState<PersonalNoteItem[]>([]);
  const [editingNoteId, setEditingNoteId] = useState<string | null>(null);
  const [editingNoteText, setEditingNoteText] = useState('');
  const [assessments, setAssessments] = useState<PagedResponse<AssessmentAttemptSummary> | null>(null);
  const [achievements, setAchievements] = useState<AchievementItem[]>([]);
  const [suggestions, setSuggestions] = useState<TopicSuggestionItem[]>([]);

  // New suggestion form
  const [sugTitle, setSugTitle] = useState('');
  const [sugDesc, setSugDesc] = useState('');
  const [sugTrack, setSugTrack] = useState('');
  const [sugBusy, setSugBusy] = useState(false);

  const loadActiveTab = useCallback(async (tab: TabId, signal?: AbortSignal) => {
    setLoading(true);
    try {
      switch (tab) {
        case 'roadmaps':
          setRoadmaps(await fetchRoadmaps(signal));
          break;
        case 'progress':
          setProgressItems(await fetchMyProgress(signal));
          break;
        case 'revisions':
          setRevisions(await fetchRevisions(signal));
          break;
        case 'bookmarks':
          setBookmarks(await fetchBookmarks(signal));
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
        case 'suggestions':
          setSuggestions(await fetchMySuggestions(signal));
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

  const handleEnrollToggle = async (rm: RoadmapSummary) => {
    try {
      if (rm.isEnrolled) {
        await leaveRoadmap(rm.id);
        setToastMsg(`Left roadmap "${rm.title}". Your progress is preserved.`);
      } else {
        await enrollRoadmap(rm.id);
        setToastMsg(`Enrolled in "${rm.title}".`);
      }
      setRoadmaps(await fetchRoadmaps());
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to update enrollment.');
    }
  };

  const openRoadmapDetail = async (id: string) => {
    setRoadmapModalOpen(true);
    setRoadmapDetail(null);
    try {
      setRoadmapDetail(await fetchRoadmapDetail(id));
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to load roadmap details.');
      setRoadmapModalOpen(false);
    }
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

  const handleRemoveBookmark = async (topicId: string) => {
    try {
      await removeBookmark(topicId);
      setBookmarks((prev) => prev.filter((b) => b.topicId !== topicId));
      setToastMsg('Bookmark removed.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to remove bookmark.');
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

  const handleCreateSuggestion = async (e: FormEvent) => {
    e.preventDefault();
    if (!sugTitle.trim()) return;
    setSugBusy(true);
    try {
      const created = await createSuggestion(
        sugTitle.trim(),
        sugDesc.trim(),
        sugTrack.trim() || undefined,
      );
      setSuggestions((prev) => [created, ...prev]);
      setSugTitle('');
      setSugDesc('');
      setSugTrack('');
      setToastMsg('Topic suggestion submitted for admin review.');
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Unable to submit suggestion.');
    } finally {
      setSugBusy(false);
    }
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>My Learning</h1>
          <p className="page-subtitle">
            Personal progress, roadmaps, revisions, bookmarks, notes, assessments, and achievements.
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

      {!loading && activeTab === 'roadmaps' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Learning Roadmaps</h2>
            <span className="badge badge-lavender">
              {roadmaps.filter((r) => r.isEnrolled).length} enrolled
            </span>
          </div>
          {roadmaps.length === 0 ? (
            <EmptyState
              icon={<Layers size={22} />}
              title="No roadmaps available"
              description="Import the master catalog to generate track-based learning roadmaps."
            />
          ) : (
            <div className="revision-list">
              {roadmaps.map((rm) => (
                <div key={rm.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.6rem' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: '0.75rem', flexWrap: 'wrap' }}>
                    <div>
                      <strong>{rm.title}</strong>
                      <p className="stat-subtext" style={{ margin: '0.2rem 0 0' }}>
                        {rm.completedTopics}/{rm.availableTopics} available mastered · {rm.totalTopics} total topics
                      </p>
                    </div>
                    <div style={{ display: 'flex', gap: '0.45rem', flexWrap: 'wrap' }}>
                      <button type="button" className="btn btn-secondary" onClick={() => void openRoadmapDetail(rm.id)}>
                        View Sequence
                      </button>
                      <button
                        type="button"
                        className={`btn ${rm.isEnrolled ? 'btn-secondary' : 'btn-primary'}`}
                        onClick={() => void handleEnrollToggle(rm)}
                      >
                        {rm.isEnrolled ? 'Leave Roadmap' : 'Enroll'}
                      </button>
                    </div>
                  </div>
                  <ProgressBar value={rm.progressPercent} tone="lavender" size="sm" label={`${rm.title} progress`} />
                  {rm.nextTopicId ? (
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                      <span className="stat-subtext">Next available: {rm.nextTopicTitle}</span>
                      <Link to={`/workspace/${rm.nextTopicId}`} className="badge badge-lavender">
                        Open Lesson
                      </Link>
                    </div>
                  ) : (
                    <span className="stat-subtext">No uncompleted published lessons in this roadmap yet.</span>
                  )}
                </div>
              ))}
            </div>
          )}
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
              {progressItems.map((item) => (
                <div key={`${item.topicId}-${item.difficultyLevel}`} className="revision-item">
                  <div className="revision-info">
                    <strong>{item.topicTitle}</strong>
                    <span>
                      {item.difficultyLevel} · Rev {item.lessonRevision}
                      {item.trackName ? ` · ${item.trackName}` : ''}
                    </span>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center' }}>
                    {item.isMastered ? <span className="badge badge-success">Mastered</span> : null}
                    <span className={`badge ${item.status === 'Completed' ? 'badge-success' : 'badge-peach'}`}>
                      {item.status}
                    </span>
                    <Link to={`/workspace/${item.topicId}?level=${encodeURIComponent(item.difficultyLevel)}`} className="badge badge-lavender">
                      Open
                    </Link>
                  </div>
                </div>
              ))}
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
                        {rev.difficultyLevel} · Interval: {rev.intervalDays}d · Due:{' '}
                        {new Date(rev.dueAtUtc).toLocaleDateString()}
                      </span>
                    </div>
                    <span className={`badge ${rev.status === 'overdue' ? 'badge-danger' : rev.status === 'due' ? 'badge-peach' : 'badge-neutral'}`}>
                      {rev.status === 'overdue' ? 'Overdue' : rev.status === 'due' ? 'Due Today' : 'Upcoming'}
                    </span>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap', alignItems: 'center' }}>
                    <Link to={`/workspace/${rev.topicId}?level=${encodeURIComponent(rev.difficultyLevel)}`} className="btn btn-secondary">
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

      {!loading && activeTab === 'bookmarks' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Bookmarks</h2>
            <span className="badge badge-neutral">{bookmarks.length} synced</span>
          </div>
          {bookmarks.length === 0 ? (
            <EmptyState
              icon={<Bookmark size={20} />}
              title="No bookmarked topics yet"
              description="Bookmark topics from the Library or Learning Workspace to keep them synced across devices."
              action={<Link to="/library" className="btn btn-primary">Browse Library</Link>}
            />
          ) : (
            <div className="revision-list">
              {bookmarks.map((bm) => (
                <div key={bm.id} className="revision-item">
                  <div className="revision-info">
                    <strong>{bm.topicTitle}</strong>
                    <span>
                      {bm.availability}
                      {bm.trackName ? ` · ${bm.trackName}` : ''}
                    </span>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center' }}>
                    {bm.availability === 'Available' ? (
                      <Link to={`/workspace/${bm.topicId}`} className="badge badge-lavender">
                        Open
                      </Link>
                    ) : (
                      <span className="badge badge-neutral">{bm.availability}</span>
                    )}
                    <button
                      type="button"
                      className="btn btn-ghost"
                      aria-label="Remove bookmark"
                      onClick={() => void handleRemoveBookmark(bm.topicId)}
                    >
                      <Trash2 size={14} />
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
                description="Submit a mandatory level assessment inside any published lesson to see your history here."
              />
            ) : (
              <div className="revision-list">
                {assessments.items.map((a) => (
                  <div key={a.id} className="revision-item">
                    <div className="revision-info">
                      <strong>{a.topicTitle}</strong>
                      <span>
                        {a.difficultyLevel} · Rev {a.lessonRevision} · {a.correctCount}/{a.totalCount} ·{' '}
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

      {!loading && activeTab === 'suggestions' ? (
        <div style={{ display: 'grid', gap: '1rem' }}>
          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Suggest a Topic</h2>
              <span className="badge badge-neutral">Reviewed manually by Admins</span>
            </div>
            <form onSubmit={(e) => void handleCreateSuggestion(e)} style={{ display: 'grid', gap: '0.75rem' }}>
              <input
                type="text"
                className="input-field"
                placeholder="Suggested topic title (required)"
                required
                maxLength={200}
                value={sugTitle}
                onChange={(e) => setSugTitle(e.target.value)}
              />
              <input
                type="text"
                className="input-field"
                placeholder="Suggested track (optional)"
                maxLength={200}
                value={sugTrack}
                onChange={(e) => setSugTrack(e.target.value)}
              />
              <textarea
                className="input-field"
                rows={3}
                placeholder="Why should this topic be added? (optional)"
                maxLength={2000}
                value={sugDesc}
                onChange={(e) => setSugDesc(e.target.value)}
              />
              <div>
                <button type="submit" className="btn btn-primary" disabled={sugBusy || !sugTitle.trim()}>
                  <Plus size={14} /> {sugBusy ? 'Submitting...' : 'Submit Suggestion'}
                </button>
              </div>
            </form>
          </section>

          <section className="bento-card">
            <div className="bento-card-header">
              <h2>My Suggestions</h2>
              <span className="badge badge-neutral">{suggestions.length}</span>
            </div>
            {suggestions.length === 0 ? (
              <EmptyState
                icon={<Lightbulb size={20} />}
                title="No suggestions submitted yet"
                description="Use the form above to suggest a new topic for consideration."
              />
            ) : (
              <div className="revision-list">
                {suggestions.map((s) => (
                  <div key={s.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.35rem' }}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                      <strong>{s.title}</strong>
                      <span className={`badge ${s.status === 'Approved' ? 'badge-success' : s.status === 'Rejected' ? 'badge-danger' : 'badge-lavender'}`}>
                        {s.status}
                      </span>
                    </div>
                    {s.suggestedTrack ? <span className="stat-subtext">Track: {s.suggestedTrack}</span> : null}
                    {s.description ? <p style={{ margin: 0, fontSize: '0.9rem' }}>{s.description}</p> : null}
                    {s.adminNotes ? (
                      <p className="stat-subtext" style={{ margin: 0 }}>
                        <strong>Admin note:</strong> {s.adminNotes}
                      </p>
                    ) : null}
                  </div>
                ))}
              </div>
            )}
          </section>
        </div>
      ) : null}

      <Modal
        open={roadmapModalOpen}
        title={roadmapDetail ? roadmapDetail.title : 'Roadmap Sequence'}
        onClose={() => setRoadmapModalOpen(false)}
      >
        {!roadmapDetail ? (
          <LoadingState label="Loading roadmap topics..." />
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
            <p className="stat-subtext" style={{ margin: 0 }}>
              {roadmapDetail.completedTopics}/{roadmapDetail.availableTopics} available topics mastered ({roadmapDetail.totalTopics} total in sequence).
            </p>
            <div className="revision-list" style={{ maxHeight: '60vh', overflowY: 'auto' }}>
              {roadmapDetail.topics.map((t) => (
                <div key={t.topicId} className="revision-item">
                  <div className="revision-info">
                    <strong>{t.sequence} · {t.title}</strong>
                    <span>
                      {t.moduleName ?? 'Module'}
                      {t.prerequisiteNames.length > 0 ? ` · Prereq: ${t.prerequisiteNames.join(', ')}` : ''}
                    </span>
                  </div>
                  <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center' }}>
                    {t.availability === 'Available' ? (
                      <Link to={`/workspace/${t.topicId}`} className={`badge ${t.isMastered ? 'badge-success' : 'badge-lavender'}`}>
                        {t.isMastered ? 'Mastered' : t.progressStatus === 'InProgress' ? 'In Progress' : 'Available'}
                      </Link>
                    ) : (
                      <span className="badge badge-neutral">Unavailable</span>
                    )}
                  </div>
                </div>
              ))}
            </div>
          </div>
        )}
      </Modal>

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
