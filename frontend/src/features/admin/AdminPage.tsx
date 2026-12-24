import { useCallback, useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  Database,
  Eye,
  EyeOff,
  FileJson,
  KeyRound,
  RefreshCw,
  ShieldCheck,
  Upload,
  UserCheck,
  UserPlus,
  Users,
  UserX,
} from 'lucide-react';
import capLessonRaw from '../../data/mock/cap-theorem.mock.json';
import { CATALOG_STATS } from '../../data/mockCatalog';
import {
  MOCK_IMPORT_HISTORY,
  MOCK_TOPIC_SUGGESTIONS,
} from '../../data/mockDashboard';
import {
  createAdminUser,
  fetchAdminUsers,
  replaceUserAccessId,
  updateUserStatus,
} from '../../lib/api';
import { useAuth } from '../../lib/auth';
import {
  validateLessonJson,
  type LessonValidationResult,
} from '../../lib/lessonValidator';
import type { AdminUserSummary, AppRole, LessonDocument } from '../../types';
import { StatCard } from '../../components/DashboardWidgets';
import { Modal, Toast } from '../../components/SharedUI';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import './admin.css';

type AdminTab = 'content' | 'users';

const ACCESS_ID_HINT =
  'Minimum 16 characters, at least 8 distinct characters, and at least 3 of: uppercase, lowercase, numbers, symbols. Avoid common words or sequences.';

export function AdminPage() {
  const { appUser } = useAuth();
  const [activeTab, setActiveTab] = useState<AdminTab>('users');
  const [toastMsg, setToastMsg] = useState<string | null>(null);

  // Content mock state (preserved from Phase 2)
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [fileName, setFileName] = useState<string | null>(null);
  const [parsedLesson, setParsedLesson] = useState<LessonDocument | null>(null);
  const [validation, setValidation] = useState<LessonValidationResult | null>(null);
  const [previewOpen, setPreviewOpen] = useState(false);

  // User Management state
  const [users, setUsers] = useState<AdminUserSummary[]>([]);
  const [usersLoading, setUsersLoading] = useState(false);
  const [usersError, setUsersError] = useState<string | null>(null);
  const [newDisplayName, setNewDisplayName] = useState('');
  const [newAccessId, setNewAccessId] = useState('');
  const [showNewAccessId, setShowNewAccessId] = useState(false);
  const [newRole, setNewRole] = useState<AppRole>('Learner');
  const [creating, setCreating] = useState(false);
  const [busyUserId, setBusyUserId] = useState<string | null>(null);

  // Replace Access ID modal state
  const [replaceTarget, setReplaceTarget] = useState<AdminUserSummary | null>(null);
  const [replacementId, setReplacementId] = useState('');
  const [showReplacementId, setShowReplacementId] = useState(false);
  const [replaceError, setReplaceError] = useState<string | null>(null);
  const [replacing, setReplacing] = useState(false);

  const loadUsers = useCallback(async (signal?: AbortSignal) => {
    setUsersLoading(true);
    setUsersError(null);
    try {
      const list = await fetchAdminUsers(signal);
      setUsers(list);
    } catch (err) {
      if (!signal?.aborted) {
        setUsersError(err instanceof Error ? err.message : 'Unable to load users.');
      }
    } finally {
      if (!signal?.aborted) {
        setUsersLoading(false);
      }
    }
  }, []);

  useEffect(() => {
    if (activeTab !== 'users') return;
    const controller = new AbortController();
    void loadUsers(controller.signal);
    return () => controller.abort();
  }, [activeTab, loadUsers]);

  const handleCreateUser = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const trimmedName = newDisplayName.trim();
    const trimmedId = newAccessId.trim();
    if (!trimmedName || !trimmedId) return;

    setCreating(true);
    setUsersError(null);
    try {
      const createdUser = await createAdminUser(trimmedName, trimmedId, newRole);
      setUsers((prev) => [createdUser, ...prev]);
      setNewDisplayName('');
      setNewAccessId('');
      setShowNewAccessId(false);
      setNewRole('Learner');
      setToastMsg(
        `Created account for ${createdUser.displayName}. Only the hash of the Access ID was stored.`,
      );
    } catch (err) {
      setUsersError(err instanceof Error ? err.message : 'Failed to create user.');
    } finally {
      setCreating(false);
    }
  };

  const openReplaceModal = (user: AdminUserSummary) => {
    setReplaceTarget(user);
    setReplacementId('');
    setShowReplacementId(false);
    setReplaceError(null);
  };

  const handleReplaceSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!replaceTarget) return;
    const trimmedId = replacementId.trim();
    if (!trimmedId) {
      setReplaceError('Enter a new strong Access ID.');
      return;
    }

    setReplacing(true);
    setReplaceError(null);
    try {
      const result = await replaceUserAccessId(replaceTarget.id, trimmedId);
      setUsers((prev) => prev.map((item) => (item.id === replaceTarget.id ? result.user : item)));
      setToastMsg(
        `Access ID replaced for ${result.user.displayName} (${result.revokedSessions} session(s) revoked).`,
      );
      setReplaceTarget(null);
      setReplacementId('');
    } catch (err) {
      setReplaceError(err instanceof Error ? err.message : 'Failed to replace Access ID.');
    } finally {
      setReplacing(false);
    }
  };

  const handleToggleStatus = async (user: AdminUserSummary) => {
    setBusyUserId(user.id);
    setUsersError(null);
    try {
      const nextActive = !user.isActive;
      const result = await updateUserStatus(user.id, nextActive);
      setUsers((prev) => prev.map((item) => (item.id === user.id ? result.user : item)));
      setToastMsg(
        nextActive
          ? `${user.displayName} activated.`
          : `${user.displayName} deactivated (${result.revokedSessions} session(s) revoked).`,
      );
    } catch (err) {
      setUsersError(err instanceof Error ? err.message : 'Failed to update account status.');
    } finally {
      setBusyUserId(null);
    }
  };

  const loadJsonContent = (name: string, text: string) => {
    setFileName(name);
    try {
      const parsed: unknown = JSON.parse(text);
      const result = validateLessonJson(parsed);
      setValidation(result);
      setParsedLesson(result.valid ? (parsed as LessonDocument) : null);
    } catch (err) {
      setParsedLesson(null);
      setValidation({
        valid: false,
        errors: [
          `Invalid JSON syntax: ${err instanceof Error ? err.message : 'Unable to parse file.'}`,
        ],
        warnings: [],
      });
    }
  };

  const handleFileChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const text = await file.text();
    loadJsonContent(file.name, text);
    e.target.value = '';
  };

  const handleLoadPilotSample = () => {
    loadJsonContent('sample-lesson.json (pilot)', JSON.stringify(capLessonRaw, null, 2));
  };

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Admin</h1>
          <p className="page-subtitle">
            Manage Access ID user accounts, review catalog metrics, and preview lesson JSON files.
          </p>
        </div>
        <span className="badge badge-success">
          <ShieldCheck size={13} />
          Admin Access Verified
        </span>
      </header>

      <div className="admin-tabs" role="tablist" aria-label="Admin sections">
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'users'}
          className={`admin-tab ${activeTab === 'users' ? 'active' : ''}`}
          onClick={() => setActiveTab('users')}
        >
          <Users size={16} />
          <span>User Management</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'content'}
          className={`admin-tab ${activeTab === 'content' ? 'active' : ''}`}
          onClick={() => setActiveTab('content')}
        >
          <FileJson size={16} />
          <span>Content & Catalog (Mock)</span>
        </button>
      </div>

      {activeTab === 'users' ? (
        <>
          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Create User Account</h2>
              <span className="badge badge-lavender">
                <KeyRound size={12} /> Manual Strong Access ID
              </span>
            </div>

            <form className="admin-create-form" onSubmit={(e) => void handleCreateUser(e)}>
              <div className="admin-form-field">
                <label htmlFor="new-user-name">Display name</label>
                <input
                  id="new-user-name"
                  type="text"
                  required
                  maxLength={120}
                  value={newDisplayName}
                  onChange={(e) => setNewDisplayName(e.target.value)}
                  placeholder="e.g. Alex Rivera"
                  disabled={creating}
                />
              </div>

              <div className="admin-form-field">
                <label htmlFor="new-user-access-id">Access ID</label>
                <div className="auth-input-wrap">
                  <input
                    id="new-user-access-id"
                    type={showNewAccessId ? 'text' : 'password'}
                    autoComplete="new-password"
                    spellCheck={false}
                    required
                    minLength={16}
                    maxLength={128}
                    value={newAccessId}
                    onChange={(e) => setNewAccessId(e.target.value)}
                    placeholder="Enter unique strong Access ID"
                    disabled={creating}
                  />
                  <button
                    type="button"
                    className="auth-eye-btn"
                    onClick={() => setShowNewAccessId((prev) => !prev)}
                    aria-label={showNewAccessId ? 'Hide Access ID' : 'Show Access ID'}
                  >
                    {showNewAccessId ? <EyeOff size={15} /> : <Eye size={15} />}
                  </button>
                </div>
              </div>

              <div className="admin-form-field admin-form-role">
                <label htmlFor="new-user-role">Role</label>
                <select
                  id="new-user-role"
                  value={newRole}
                  onChange={(e) => setNewRole(e.target.value as AppRole)}
                  disabled={creating}
                >
                  <option value="Learner">Learner</option>
                  <option value="Admin">Admin</option>
                </select>
              </div>

              <button type="submit" className="btn btn-primary" disabled={creating}>
                <UserPlus size={15} />
                {creating ? 'Creating...' : 'Create User'}
              </button>
            </form>

            <p className="access-id-warning" style={{ marginTop: '0.7rem' }}>
              {ACCESS_ID_HINT} Stored strictly as a hash and never displayed again after creation.
            </p>
          </section>

          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Users ({users.length})</h2>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => void loadUsers()}
                disabled={usersLoading}
              >
                <RefreshCw size={14} />
                Refresh
              </button>
            </div>

            {usersError ? (
              <div className="admin-inline-error" role="alert">
                {usersError}
              </div>
            ) : null}

            <div className="data-table-wrap">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>Display Name</th>
                    <th>Role</th>
                    <th>Status</th>
                    <th>Last Login</th>
                    <th>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {usersLoading && users.length === 0 ? (
                    <tr>
                      <td colSpan={5} style={{ textAlign: 'center', color: 'var(--color-text-muted)' }}>
                        Loading users...
                      </td>
                    </tr>
                  ) : users.length === 0 ? (
                    <tr>
                      <td colSpan={5} style={{ textAlign: 'center', color: 'var(--color-text-muted)' }}>
                        No user accounts found.
                      </td>
                    </tr>
                  ) : (
                    users.map((user) => {
                      const isSelf = appUser?.userId === user.id;
                      const isBusy = busyUserId === user.id;
                      return (
                        <tr key={user.id}>
                          <td>
                            <strong>{user.displayName}</strong>
                            {isSelf ? (
                              <span className="badge badge-neutral" style={{ marginLeft: '0.45rem' }}>
                                You
                              </span>
                            ) : null}
                          </td>
                          <td>
                            <span
                              className={`badge ${
                                user.role === 'Admin' ? 'badge-lavender' : 'badge-neutral'
                              }`}
                            >
                              {user.role}
                            </span>
                          </td>
                          <td>
                            <span
                              className={`badge ${
                                user.isActive ? 'badge-success' : 'badge-danger'
                              }`}
                            >
                              {user.isActive ? 'Active' : 'Inactive'}
                            </span>
                          </td>
                          <td>
                            {user.lastLoginAtUtc
                              ? new Date(user.lastLoginAtUtc).toLocaleString()
                              : 'Never'}
                          </td>
                          <td>
                            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                              <button
                                type="button"
                                className="btn btn-secondary"
                                disabled={isBusy}
                                onClick={() => openReplaceModal(user)}
                                title="Manually replace Access ID and revoke existing sessions"
                              >
                                <KeyRound size={13} />
                                Replace ID
                              </button>
                              <button
                                type="button"
                                className="btn btn-secondary"
                                disabled={isBusy || (isSelf && user.isActive)}
                                onClick={() => void handleToggleStatus(user)}
                                title={
                                  isSelf && user.isActive
                                    ? 'You cannot deactivate your own Admin account'
                                    : user.isActive
                                      ? 'Deactivate account and revoke sessions'
                                      : 'Reactivate account'
                                }
                              >
                                {user.isActive ? <UserX size={13} /> : <UserCheck size={13} />}
                                {user.isActive ? 'Deactivate' : 'Activate'}
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </>
      ) : (
        <>
          <div className="admin-banner">
            <strong>Content Preview Notice:</strong>
            <span>
              Lesson JSON validation, preview, draft/published states, and catalog stats remain{' '}
              <strong>mocked locally</strong> until content import APIs are implemented in a later phase.
            </span>
          </div>

          <div className="stats-row">
            <StatCard
              label="Catalog Tracks"
              value={CATALOG_STATS.tracks}
              subtext={`${CATALOG_STATS.modules} modules`}
              icon={<Database size={20} />}
              tone="lavender"
            />
            <StatCard
              label="Catalog Topics"
              value={CATALOG_STATS.topics.toLocaleString()}
              subtext={`${CATALOG_STATS.subtopics.toLocaleString()} subtopics`}
              icon={<FileJson size={20} />}
              tone="peach"
            />
            <StatCard
              label="Published Lessons"
              value={CATALOG_STATS.availableLessons}
              subtext="CAP Theorem pilot"
              icon={<CheckCircle2 size={20} />}
              tone="lavender"
            />
            <StatCard
              label="Source Records"
              value={CATALOG_STATS.sourceRecordsExcluded.toLocaleString()}
              subtext="Provenance only"
              icon={<AlertTriangle size={20} />}
              tone="neutral"
            />
          </div>

          <section className="bento-card">
            <div className="bento-card-header">
              <h2>Lesson JSON Upload & Preview (Mock Validator)</h2>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={handleLoadPilotSample}
              >
                Load Pilot CAP JSON
              </button>
            </div>

            <div className="upload-zone">
              <Upload size={26} style={{ color: 'var(--color-lavender)' }} />
              <h3>Select a lesson JSON file</h3>
              <p>
                Validates structure against the V1.0 lesson contract rules (required fields, ID
                patterns, unique IDs, known block types, supported simulations, assessment range).
                Never executes uploaded HTML or scripts.
              </p>
              <input
                ref={fileInputRef}
                type="file"
                accept=".json,application/json"
                onChange={(e) => void handleFileChange(e)}
                className="sr-only"
                aria-label="Upload lesson JSON file"
              />
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => fileInputRef.current?.click()}
              >
                Choose JSON File
              </button>
            </div>

            {validation ? (
              <div className="validation-panel" style={{ marginTop: '1rem' }}>
                <div className="bento-card-header" style={{ marginBottom: 0 }}>
                  <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', flexWrap: 'wrap' }}>
                    <span className={`badge ${validation.valid ? 'badge-success' : 'badge-danger'}`}>
                      {validation.valid ? 'Client Validation Passed' : 'Validation Failed'}
                    </span>
                    <strong>{fileName}</strong>
                  </div>

                  {validation.valid && parsedLesson ? (
                    <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        onClick={() => setPreviewOpen(true)}
                      >
                        <Eye size={14} /> Preview Lesson
                      </button>
                      <button
                        type="button"
                        className="btn btn-primary"
                        onClick={() =>
                          setToastMsg(
                            'Mock publish simulated only — server-side publishing arrives in a later phase.',
                          )
                        }
                      >
                        Simulate Publish (Mock)
                      </button>
                    </div>
                  ) : null}
                </div>

                {validation.summary ? (
                  <div className="topic-meta-row">
                    <span>Topic: {validation.summary.title}</span>
                    <span>ID: {validation.summary.topicId}</span>
                    <span>Rev: {validation.summary.revision}</span>
                    <span>Levels: {validation.summary.levelCount}</span>
                    <span>Sections: {validation.summary.sectionCount}</span>
                    <span>Blocks: {validation.summary.blockCount}</span>
                    <span>Questions: {validation.summary.questionCount}</span>
                  </div>
                ) : null}

                {validation.errors.length > 0 ? (
                  <ul className="validation-list errors">
                    {validation.errors.map((err) => (
                      <li key={err}>{err}</li>
                    ))}
                  </ul>
                ) : null}

                {validation.warnings.length > 0 ? (
                  <ul className="validation-list warnings">
                    {validation.warnings.map((warn) => (
                      <li key={warn}>{warn}</li>
                    ))}
                  </ul>
                ) : null}
              </div>
            ) : null}
          </section>

          <div className="bento-grid-main">
            <section className="bento-card span-7">
              <div className="bento-card-header">
                <h2>Import History (Mock)</h2>
                <span className="badge badge-neutral">Draft & Published</span>
              </div>
              <div className="data-table-wrap">
                <table className="data-table">
                  <thead>
                    <tr>
                      <th>Topic ID</th>
                      <th>Title</th>
                      <th>Rev</th>
                      <th>Status</th>
                      <th>Note</th>
                    </tr>
                  </thead>
                  <tbody>
                    {MOCK_IMPORT_HISTORY.map((row) => (
                      <tr key={row.id}>
                        <td>
                          <code>{row.topicId}</code>
                        </td>
                        <td>
                          <strong>{row.title}</strong>
                        </td>
                        <td>{row.revision}</td>
                        <td>
                          <span
                            className={`badge ${
                              row.status === 'Published' ? 'badge-success' : 'badge-peach'
                            }`}
                          >
                            {row.status}
                          </span>
                        </td>
                        <td>{row.importedAt}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </section>

            <section className="bento-card span-5">
              <div className="bento-card-header">
                <h2>Topic Suggestions (Mock)</h2>
              </div>
              <div className="revision-list">
                {MOCK_TOPIC_SUGGESTIONS.map((sug) => (
                  <div key={sug.id} className="revision-item">
                    <div className="revision-info">
                      <strong>{sug.title}</strong>
                      <span>
                        {sug.track} · {sug.votes} votes
                      </span>
                    </div>
                    <span className="badge badge-lavender">{sug.status}</span>
                  </div>
                ))}
              </div>
            </section>
          </div>

          <Modal
            open={previewOpen && parsedLesson !== null}
            title={
              parsedLesson
                ? `Preview: ${parsedLesson.title} (Rev ${parsedLesson.revision})`
                : 'Preview'
            }
            onClose={() => setPreviewOpen(false)}
          >
            {parsedLesson ? (
              <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
                <p className="page-subtitle">
                  Rendering first section of <strong>{parsedLesson.levels[0]?.level}</strong> level
                  using safe content block renderer:
                </p>
                {parsedLesson.levels[0]?.sections[0]?.blocks.map((block) => (
                  <ContentBlockRenderer key={block.id} block={block} />
                ))}
                <pre className="preview-json">{JSON.stringify(parsedLesson, null, 2)}</pre>
              </div>
            ) : null}
          </Modal>
        </>
      )}

      <Modal
        open={replaceTarget !== null}
        title={replaceTarget ? `Replace Access ID: ${replaceTarget.displayName}` : 'Replace Access ID'}
        onClose={() => {
          if (!replacing) setReplaceTarget(null);
        }}
      >
        <form
          onSubmit={(e) => void handleReplaceSubmit(e)}
          style={{ display: 'flex', flexDirection: 'column', gap: '0.9rem' }}
        >
          <p className="page-subtitle">
            All active sessions for <strong>{replaceTarget?.displayName}</strong> will be revoked
            immediately when the new Access ID is saved.
          </p>

          {replaceError ? (
            <div className="admin-inline-error" role="alert" style={{ marginBottom: 0 }}>
              {replaceError}
            </div>
          ) : null}

          <div className="admin-form-field">
            <label htmlFor="replace-access-id">New Access ID</label>
            <div className="auth-input-wrap">
              <input
                id="replace-access-id"
                type={showReplacementId ? 'text' : 'password'}
                autoComplete="new-password"
                spellCheck={false}
                required
                minLength={16}
                maxLength={128}
                value={replacementId}
                onChange={(e) => setReplacementId(e.target.value)}
                placeholder="Enter new unique strong Access ID"
                disabled={replacing}
              />
              <button
                type="button"
                className="auth-eye-btn"
                onClick={() => setShowReplacementId((prev) => !prev)}
                aria-label={showReplacementId ? 'Hide Access ID' : 'Show Access ID'}
              >
                {showReplacementId ? <EyeOff size={15} /> : <Eye size={15} />}
              </button>
            </div>
          </div>

          <p className="access-id-warning">{ACCESS_ID_HINT}</p>

          <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end' }}>
            <button
              type="button"
              className="btn btn-secondary"
              disabled={replacing}
              onClick={() => setReplaceTarget(null)}
            >
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={replacing}>
              {replacing ? 'Saving...' : 'Save New Access ID'}
            </button>
          </div>
        </form>
      </Modal>

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
