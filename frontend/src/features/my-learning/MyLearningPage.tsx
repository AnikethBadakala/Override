import { useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Award, Bookmark, CheckCircle2, Lock, StickyNote } from 'lucide-react';
import { ALL_SAMPLE_TOPICS } from '../../data/mockCatalog';
import {
  ACTIVE_ROADMAPS,
  MOCK_ACHIEVEMENTS,
  MOCK_ASSESSMENT_HISTORY,
  MOCK_USER_STATS,
  PENDING_REVISIONS,
} from '../../data/mockDashboard';
import { loadBookmarks, loadNote } from '../../lib/storage';
import { LearningTrackCard } from '../../components/dashboard/LearningTrackCard';
import { ProgressBar } from '../../components/dashboard/ProgressBar';
import { RevisionCard } from '../../components/dashboard/RevisionCard';
import { EmptyState } from '../../components/shared/EmptyState';
import './my-learning.css';

const TABS = [
  { id: 'roadmaps', label: 'Active Roadmaps' },
  { id: 'progress', label: 'Learning Progress' },
  { id: 'revisions', label: 'Revision Queue' },
  { id: 'bookmarks', label: 'Bookmarks' },
  { id: 'notes', label: 'Personal Notes' },
  { id: 'assessments', label: 'Assessment History' },
  { id: 'achievements', label: 'Achievements' },
] as const;

type TabId = (typeof TABS)[number]['id'];

const CALENDAR_HEAT = [
  1, 2, 0, 3, 2, 4, 1, 0, 2, 3, 1, 2, 4, 3,
  2, 1, 3, 4, 2, 1, 0, 2, 3, 2, 4, 3, 1, 2,
];

export function MyLearningPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const initialTab = searchParams.get('tab') as TabId | null;
  const [activeTab, setActiveTab] = useState<TabId>(
    TABS.some((t) => t.id === initialTab) && initialTab ? initialTab : 'roadmaps',
  );

  const bookmarkedTopics = useMemo(() => {
    const ids = new Set(loadBookmarks());
    return ALL_SAMPLE_TOPICS.filter((t) => ids.has(t.nodeId));
  }, [activeTab]);

  const savedNotes = useMemo(() => {
    return ALL_SAMPLE_TOPICS.map((t) => ({
      topic: t,
      note: loadNote(t.nodeId),
    })).filter((item) => item.note.trim().length > 0);
  }, [activeTab]);

  const handleTab = (id: TabId) => {
    setActiveTab(id);
    setSearchParams({ tab: id });
  };

  const xpIntoLevel = MOCK_USER_STATS.xp - MOCK_USER_STATS.xpForCurrentLevel;
  const xpSpan = MOCK_USER_STATS.xpForNextLevel - MOCK_USER_STATS.xpForCurrentLevel;

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>My Learning</h1>
          <p className="page-subtitle">
            Track your roadmaps, revisions, bookmarks, notes, assessments, and XP.
          </p>
        </div>
        <span className="badge badge-lavender">
          Level {MOCK_USER_STATS.level} · {MOCK_USER_STATS.xp.toLocaleString()} XP (mock)
        </span>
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

      {activeTab === 'roadmaps' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Active Roadmaps</h2>
            <span className="badge badge-neutral">Mock progress</span>
          </div>
          <div className="mylearning-grid">
            {ACTIVE_ROADMAPS.map((rm) => (
              <LearningTrackCard
                key={rm.id}
                title={rm.title}
                description={rm.description}
                progressPercent={rm.progressPercent}
                nextTopicId={rm.nextTopicId}
                nextTopicTitle={rm.nextTopicTitle}
                accent={rm.accent}
              />
            ))}
          </div>
        </section>
      ) : null}

      {activeTab === 'progress' ? (
        <div className="bento-grid-main">
          <section className="bento-card span-6">
            <div className="bento-card-header">
              <h2>XP & Level Progression</h2>
              <span className="badge badge-peach">Lv. {MOCK_USER_STATS.level}</span>
            </div>
            <p className="page-subtitle" style={{ marginBottom: '0.85rem' }}>
              {xpIntoLevel} / {xpSpan} XP toward Level {MOCK_USER_STATS.level + 1}
            </p>
            <ProgressBar value={(xpIntoLevel / xpSpan) * 100} tone="peach" />
            <div style={{ marginTop: '1.25rem' }}>
              <div className="bento-card-header" style={{ marginBottom: '0.5rem' }}>
                <h3>Learning Activity Calendar (28 days)</h3>
              </div>
              <div className="calendar-grid" role="img" aria-label="28-day learning activity heatmap">
                {CALENDAR_HEAT.map((lvl, idx) => (
                  <div
                    key={idx}
                    className={`calendar-cell ${lvl > 0 ? `lvl-${lvl}` : ''}`}
                    title={`Day ${idx + 1}: activity level ${lvl}`}
                  />
                ))}
              </div>
            </div>
          </section>

          <section className="bento-card span-6">
            <div className="bento-card-header">
              <h2>Topics by Status</h2>
            </div>
            <div className="revision-list">
              {ALL_SAMPLE_TOPICS.map((topic) => (
                <div key={topic.nodeId} className="revision-item">
                  <div className="revision-info">
                    <strong>{topic.name}</strong>
                    <span>{topic.sequence}</span>
                  </div>
                  <span
                    className={`badge ${
                      topic.progress === 'Completed'
                        ? 'badge-success'
                        : topic.progress === 'In Progress'
                          ? 'badge-lavender'
                          : 'badge-neutral'
                    }`}
                  >
                    {topic.progress}
                  </span>
                </div>
              ))}
            </div>
          </section>
        </div>
      ) : null}

      {activeTab === 'revisions' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Revision Queue</h2>
            <span className="badge badge-warning">{PENDING_REVISIONS.length} pending</span>
          </div>
          <div className="revision-list">
            {PENDING_REVISIONS.map((rev) => (
              <RevisionCard
                key={rev.id}
                topicId={rev.topicId}
                topicTitle={rev.topicTitle}
                sectionTitle={rev.sectionTitle}
                dueLabel={rev.dueLabel}
                urgency={rev.urgency}
              />
            ))}
          </div>
        </section>
      ) : null}

      {activeTab === 'bookmarks' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Bookmarks</h2>
            <span className="badge badge-neutral">Stored locally</span>
          </div>
          {bookmarkedTopics.length === 0 ? (
            <EmptyState
              icon={<Bookmark size={20} />}
              title="No bookmarked topics yet"
              description="Bookmark topics from the Library or Learning Workspace to keep them handy here."
              action={
                <Link to="/library" className="btn btn-primary">
                  Browse Library
                </Link>
              }
            />
          ) : (
            <div className="revision-list">
              {bookmarkedTopics.map((topic) => (
                <Link
                  key={topic.nodeId}
                  to={`/workspace/${topic.nodeId}`}
                  className="revision-item"
                >
                  <div className="revision-info">
                    <strong>{topic.name}</strong>
                    <span>{topic.description}</span>
                  </div>
                  <span className="badge badge-lavender">Open</span>
                </Link>
              ))}
            </div>
          )}
        </section>
      ) : null}

      {activeTab === 'notes' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Personal Notes</h2>
            <span className="badge badge-neutral">Stored locally</span>
          </div>
          {savedNotes.length === 0 ? (
            <EmptyState
              icon={<StickyNote size={20} />}
              title="No notes saved yet"
              description="Open the Notes panel in the Learning Workspace to jot down takeaways."
              action={
                <Link to="/workspace/OVR-4825AC2CCDC0A06E" className="btn btn-primary">
                  Open CAP Theorem
                </Link>
              }
            />
          ) : (
            <div className="revision-list">
              {savedNotes.map(({ topic, note }) => (
                <div key={topic.nodeId} className="revision-item" style={{ alignItems: 'flex-start' }}>
                  <div className="revision-info" style={{ gap: '0.35rem' }}>
                    <strong>{topic.name}</strong>
                    <span style={{ whiteSpace: 'pre-wrap' }}>{note}</span>
                  </div>
                  <Link to={`/workspace/${topic.nodeId}`} className="badge badge-lavender">
                    Edit
                  </Link>
                </div>
              ))}
            </div>
          )}
        </section>
      ) : null}

      {activeTab === 'assessments' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Assessment History</h2>
            <span className="badge badge-neutral">Mock records</span>
          </div>
          <div className="data-table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Topic</th>
                  <th>Level</th>
                  <th>Score</th>
                  <th>Pass Threshold</th>
                  <th>Result</th>
                  <th>Recorded</th>
                </tr>
              </thead>
              <tbody>
                {MOCK_ASSESSMENT_HISTORY.map((row) => (
                  <tr key={row.id}>
                    <td>
                      <strong>{row.topicTitle}</strong>
                    </td>
                    <td>{row.level}</td>
                    <td>{row.scorePercent}%</td>
                    <td>{row.passPercent}%</td>
                    <td>
                      <span className={`badge ${row.passed ? 'badge-success' : 'badge-warning'}`}>
                        {row.passed ? 'Passed' : 'Needs Retry'}
                      </span>
                    </td>
                    <td>{row.date}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      ) : null}

      {activeTab === 'achievements' ? (
        <section className="bento-card">
          <div className="bento-card-header">
            <h2>Achievements</h2>
            <span className="badge badge-peach">
              {MOCK_ACHIEVEMENTS.filter((a) => a.earned).length}/{MOCK_ACHIEVEMENTS.length} earned
            </span>
          </div>
          <div className="mylearning-grid">
            {MOCK_ACHIEVEMENTS.map((ach) => (
              <div key={ach.id} className={`achievement-card ${ach.earned ? '' : 'locked'}`}>
                <div className={`stat-icon stat-icon-${ach.accent}`}>
                  {ach.earned ? <Award size={20} /> : <Lock size={18} />}
                </div>
                <div className="revision-info" style={{ gap: '0.2rem' }}>
                  <strong>
                    {ach.title}{' '}
                    {ach.earned ? (
                      <CheckCircle2
                        size={14}
                        style={{ display: 'inline', verticalAlign: 'middle', color: 'var(--color-success)' }}
                      />
                    ) : null}
                  </strong>
                  <span>{ach.description}</span>
                </div>
              </div>
            ))}
          </div>
        </section>
      ) : null}
    </div>
  );
}
