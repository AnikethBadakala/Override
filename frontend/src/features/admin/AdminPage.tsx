import { lazy, Suspense, useCallback, useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import {
  AlertTriangle,
  BarChart3,
  CheckCircle2,
  Database,
  Eye,
  EyeOff,
  FileJson,
  FileSpreadsheet,
  FolderGit2,
  History,
  KeyRound,
  Layers,
  MoreVertical,
  RefreshCw,
  RotateCcw,
  Send,
  ShieldCheck,
  Sparkles,
  Trash2,
  Upload,
  UserCheck,
  UserPlus,
  Users,
  UserX,
} from 'lucide-react';
import {
  createAdminUser,
  fetchAdminCatalogAvailability,
  fetchAdminCatalogStats,
  fetchAdminLessonDetail,
  fetchAdminLessons,
  fetchAdminLibraryStats,
  fetchAdminSuggestions,
  fetchAdminUsers,
  fetchImportHistory,
  importCatalogCsv,
  importLessonFiles,
  previewCatalogCsv,
  publishAdminLesson,
  replaceUserAccessId,
  reviewAdminSuggestion,
  updateUserStatus,
  validateCatalogCsv,
  validateLessonFiles,
} from '../../lib/api';
import { useAuth } from '../../lib/auth';
import type {
  AdminCatalogStats,
  AdminLessonDetail,
  AdminLessonSummary,
  AdminLibraryStats,
  AdminTopicAvailabilityItem,
  AdminUserSummary,
  AppRole,
  BulkLessonImportResponse,
  CatalogImportResponse,
  CatalogPreviewResponse,
  CatalogValidationResponse,
  DifficultyLevel,
  ImportHistoryItem,
  LessonDocument,
  PagedResponse,
  ServerLessonValidationItem,
  TopicSuggestionItem,
} from '../../types';
import { StatCard } from '../../components/DashboardWidgets';
import { EmptyState, LoadingState, Modal, Toast } from '../../components/SharedUI';
import { ContentBlockRenderer } from '../../components/ContentBlockRenderer';
import { AssessmentPanel } from '../../components/workspace/AssessmentPanel';
import { flattenLevelSections } from '../../lib/lessonHierarchy';
import {
  CategoriesCollectionsPanel,
  ImportV2Panel,
} from './KnowledgeLibraryAdmin';
import { ContentLifecyclePanel } from './ContentLifecyclePanel';
import { UnifiedTopicsPanel } from './UnifiedTopicsPanel';
import { ProjectManagementAdmin } from './ProjectManagementAdmin';
import { UserDataActionModal, type UserDataActionMode } from './UserDataActionModal';
import { AdminAssessmentSummariesPanel } from './AdminAssessmentSummariesPanel';
import { AssessmentPromptsAdmin } from './AssessmentPromptsAdmin';
import './admin.css';

const LearningAnalyticsPanel = lazy(() =>
  import('./LearningAnalyticsPanel').then((m) => ({ default: m.LearningAnalyticsPanel })),
);
const ProjectAnalyticsPanel = lazy(() =>
  import('./ProjectAnalyticsPanel').then((m) => ({ default: m.ProjectAnalyticsPanel })),
);

type AdminTab = 'users' | 'content' | 'projects' | 'prompts' | 'analytics';
type AnalyticsSubTab = 'knowledge' | 'projects' | 'assessments';
type ContentSubTab = 'categories' | 'topics' | 'import-v2' | 'manage' | 'lifecycle' | 'lessons' | 'catalog' | 'availability' | 'history';

const ACCESS_ID_HINT =
  'Minimum 16 characters, at least 8 distinct characters, and at least 3 of: uppercase, lowercase, numbers, symbols. Avoid common words or sequences.';

function statusBadgeClass(status: string): string {
  switch (status) {
    case 'Succeeded':
    case 'Published':
    case 'Available':
      return 'badge-success';
    case 'NoOp':
      return 'badge-lavender';
    case 'Conflict':
    case 'Failed':
      return 'badge-danger';
    case 'Draft':
      return 'badge-peach';
    default:
      return 'badge-neutral';
  }
}

export function AdminPage() {
  const { appUser } = useAuth();
  const [activeTab, setActiveTab] = useState<AdminTab>('users');
  const [analyticsSubTab, setAnalyticsSubTab] = useState<AnalyticsSubTab>('knowledge');
  const [contentSubTab, setContentSubTab] = useState<ContentSubTab>('topics');
  const [importTargetTopicId, setImportTargetTopicId] = useState<string | null>(null);
  const [libraryStats, setLibraryStats] = useState<AdminLibraryStats | null>(null);
  const [toastMsg, setToastMsg] = useState<string | null>(null);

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

  // User data management menu & modal state
  const [openMenuUserId, setOpenMenuUserId] = useState<string | null>(null);
  const [userActionTarget, setUserActionTarget] = useState<AdminUserSummary | null>(null);
  const [userActionMode, setUserActionMode] = useState<UserDataActionMode>('reset');

  // Catalog Stats & CSV Import state
  const [, setCatalogStats] = useState<AdminCatalogStats | null>(null);
  const [catalogStatsError, setCatalogStatsError] = useState<string | null>(null);
  const csvInputRef = useRef<HTMLInputElement>(null);
  const [csvFile, setCsvFile] = useState<File | null>(null);
  const [catalogBusy, setCatalogBusy] = useState<'validate' | 'preview' | 'import' | null>(null);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [catalogValidation, setCatalogValidation] = useState<CatalogValidationResponse | null>(null);
  const [catalogPreview, setCatalogPreview] = useState<CatalogPreviewResponse | null>(null);
  const [catalogImportResult, setCatalogImportResult] = useState<CatalogImportResponse | null>(null);

  // Lesson Upload & Import state
  const lessonInputRef = useRef<HTMLInputElement>(null);
  const [selectedLessonFiles, setSelectedLessonFiles] = useState<File[]>([]);
  const [lessonBusy, setLessonBusy] = useState<'validate' | 'import' | null>(null);
  const [lessonError, setLessonError] = useState<string | null>(null);
  const [lessonValidations, setLessonValidations] = useState<ServerLessonValidationItem[] | null>(null);
  const [lessonImportResult, setLessonImportResult] = useState<BulkLessonImportResponse | null>(null);

  // Draft & Published Lessons Management state
  const [lessonStatusFilter, setLessonStatusFilter] = useState<string>('');
  const [lessonsPage, setLessonsPage] = useState<PagedResponse<AdminLessonSummary> | null>(null);
  const [lessonsLoading, setLessonsLoading] = useState(false);
  const [publishingId, setPublishingId] = useState<string | null>(null);

  // Preview modal (shared for local upload preview and server-stored lesson preview)
  const [previewDoc, setPreviewDoc] = useState<LessonDocument | null>(null);
  const [previewMeta, setPreviewMeta] = useState<{ title: string; status: string; revision: number } | null>(null);
  const [previewLevel, setPreviewLevel] = useState<DifficultyLevel>('beginner');
  const [previewOpen, setPreviewOpen] = useState(false);
  const [previewLoading, setPreviewLoading] = useState(false);

  // Availability Overview state
  const [availSearch, setAvailSearch] = useState('');
  const [availFilter, setAvailFilter] = useState('');
  const [availPageNum, setAvailPageNum] = useState(1);
  const [availPage, setAvailPage] = useState<PagedResponse<AdminTopicAvailabilityItem> | null>(null);
  const [availLoading, setAvailLoading] = useState(false);

  // Import History state
  const [historyTypeFilter, setHistoryTypeFilter] = useState('');
  const [historyPageNum, setHistoryPageNum] = useState(1);
  const [historyPage, setHistoryPage] = useState<PagedResponse<ImportHistoryItem> | null>(null);
  const [historyLoading, setHistoryLoading] = useState(false);
  const [historyDetail, setHistoryDetail] = useState<ImportHistoryItem | null>(null);

  // Admin Topic Suggestions state
  const [suggestionsPage, setSuggestionsPage] = useState<PagedResponse<TopicSuggestionItem> | null>(null);
  const [suggestionsLoading, setSuggestionsLoading] = useState(false);
  const [suggestionNotes, setSuggestionNotes] = useState<Record<string, string>>({});
  const [suggestionBusyId, setSuggestionBusyId] = useState<string | null>(null);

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
      if (!signal?.aborted) setUsersLoading(false);
    }
  }, []);

  const loadCatalogStats = useCallback(async (signal?: AbortSignal) => {
    setCatalogStatsError(null);
    try {
      const [stats, libStats] = await Promise.all([
        fetchAdminCatalogStats(signal),
        fetchAdminLibraryStats(signal),
      ]);
      setCatalogStats(stats);
      setLibraryStats(libStats);
    } catch (err) {
      if (!signal?.aborted) {
        setCatalogStatsError(err instanceof Error ? err.message : 'Unable to load library stats.');
      }
    }
  }, []);

  const loadAdminLessons = useCallback(async (signal?: AbortSignal) => {
    setLessonsLoading(true);
    try {
      const res = await fetchAdminLessons(
        { status: lessonStatusFilter || undefined, page: 1, pageSize: 50 },
        signal,
      );
      setLessonsPage(res);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Failed to load lessons.');
      }
    } finally {
      if (!signal?.aborted) setLessonsLoading(false);
    }
  }, [lessonStatusFilter]);

  const loadAvailability = useCallback(async (signal?: AbortSignal) => {
    setAvailLoading(true);
    try {
      const res = await fetchAdminCatalogAvailability(
        {
          search: availSearch.trim() || undefined,
          availability: availFilter || undefined,
          page: availPageNum,
          pageSize: 20,
        },
        signal,
      );
      setAvailPage(res);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Failed to load availability overview.');
      }
    } finally {
      if (!signal?.aborted) setAvailLoading(false);
    }
  }, [availSearch, availFilter, availPageNum]);

  const loadImportHistory = useCallback(async (signal?: AbortSignal) => {
    setHistoryLoading(true);
    try {
      const res = await fetchImportHistory(
        { type: historyTypeFilter || undefined, page: historyPageNum, pageSize: 20 },
        signal,
      );
      setHistoryPage(res);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Failed to load import history.');
      }
    } finally {
      if (!signal?.aborted) setHistoryLoading(false);
    }
  }, [historyTypeFilter, historyPageNum]);

  useEffect(() => {
    if (activeTab !== 'users') return;
    const controller = new AbortController();
    void loadUsers(controller.signal);
    return () => controller.abort();
  }, [activeTab, loadUsers]);

  useEffect(() => {
    if (activeTab !== 'content') return;
    const controller = new AbortController();
    void loadCatalogStats(controller.signal);
    return () => controller.abort();
  }, [activeTab, loadCatalogStats]);

  const loadAdminSuggestions = useCallback(async (signal?: AbortSignal) => {
    setSuggestionsLoading(true);
    try {
      const res = await fetchAdminSuggestions({ page: 1, pageSize: 25 }, signal);
      setSuggestionsPage(res);
    } catch (err) {
      if (!signal?.aborted) {
        setToastMsg(err instanceof Error ? err.message : 'Failed to load topic suggestions.');
      }
    } finally {
      if (!signal?.aborted) setSuggestionsLoading(false);
    }
  }, []);

  const handleReviewSuggestion = async (
    id: string,
    status: 'Approved' | 'Rejected',
  ) => {
    setSuggestionBusyId(id);
    try {
      const updated = await reviewAdminSuggestion(id, status, suggestionNotes[id]);
      setSuggestionsPage((prev) =>
        prev
          ? {
              ...prev,
              items: prev.items.map((s) => (s.id === id ? updated : s)),
            }
          : prev,
      );
      setToastMsg(`Suggestion marked ${status}. Master catalog was not modified.`);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Failed to review suggestion.');
    } finally {
      setSuggestionBusyId(null);
    }
  };

  useEffect(() => {
    if (activeTab !== 'content') return;
    const controller = new AbortController();
    if (contentSubTab === 'manage') void loadAdminLessons(controller.signal);
    if (contentSubTab === 'availability') void loadAvailability(controller.signal);
    if (contentSubTab === 'history') {
      void loadImportHistory(controller.signal);
      void loadAdminSuggestions(controller.signal);
    }
    return () => controller.abort();
  }, [activeTab, contentSubTab, loadAdminLessons, loadAvailability, loadImportHistory, loadAdminSuggestions]);

  // --- User Management handlers ---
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
    setOpenMenuUserId(null);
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

  const openUserDataModal = (user: AdminUserSummary, mode: UserDataActionMode) => {
    setOpenMenuUserId(null);
    setUserActionMode(mode);
    setUserActionTarget(user);
  };

  // --- Catalog CSV Import handlers ---
  const handleCsvFileChange = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0] ?? null;
    setCsvFile(file);
    setCatalogValidation(null);
    setCatalogPreview(null);
    setCatalogImportResult(null);
    setCatalogError(null);
    e.target.value = '';
  };

  const handleCatalogValidate = async () => {
    if (!csvFile) return;
    setCatalogBusy('validate');
    setCatalogError(null);
    setCatalogImportResult(null);
    try {
      const result = await validateCatalogCsv(csvFile);
      setCatalogValidation(result);
    } catch (err) {
      setCatalogError(err instanceof Error ? err.message : 'Validation failed.');
    } finally {
      setCatalogBusy(null);
    }
  };

  const handleCatalogPreview = async () => {
    if (!csvFile) return;
    setCatalogBusy('preview');
    setCatalogError(null);
    setCatalogImportResult(null);
    try {
      const result = await previewCatalogCsv(csvFile);
      setCatalogPreview(result);
    } catch (err) {
      setCatalogError(err instanceof Error ? err.message : 'Preview failed.');
    } finally {
      setCatalogBusy(null);
    }
  };

  const handleCatalogImport = async () => {
    if (!csvFile) return;
    setCatalogBusy('import');
    setCatalogError(null);
    try {
      const { data } = await importCatalogCsv(csvFile);
      setCatalogImportResult(data);
      setToastMsg(data.message);
      await loadCatalogStats();
    } catch (err) {
      setCatalogError(err instanceof Error ? err.message : 'Catalog import failed.');
    } finally {
      setCatalogBusy(null);
    }
  };

  // --- Lesson JSON Upload & Import handlers ---
  const handleLessonFilesChange = (e: ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(e.target.files ?? []);
    setSelectedLessonFiles(files);
    setLessonValidations(null);
    setLessonImportResult(null);
    setLessonError(null);
    e.target.value = '';
  };

  const handleValidateLessons = async () => {
    if (selectedLessonFiles.length === 0) return;
    setLessonBusy('validate');
    setLessonError(null);
    setLessonImportResult(null);
    try {
      const res = await validateLessonFiles(selectedLessonFiles);
      setLessonValidations(res.results);
    } catch (err) {
      setLessonError(err instanceof Error ? err.message : 'Lesson validation failed.');
    } finally {
      setLessonBusy(null);
    }
  };

  const handleImportLessons = async () => {
    if (selectedLessonFiles.length === 0) return;
    setLessonBusy('import');
    setLessonError(null);
    try {
      const res = await importLessonFiles(selectedLessonFiles);
      setLessonImportResult(res);
      setToastMsg(
        `Processed ${res.totalFiles} file(s): ${res.succeededCount} drafted, ${res.noOpCount} no-op, ${res.conflictCount} conflict, ${res.failedCount} failed.`,
      );
      await loadCatalogStats();
    } catch (err) {
      setLessonError(err instanceof Error ? err.message : 'Lesson import failed.');
    } finally {
      setLessonBusy(null);
    }
  };

  const openLocalLessonPreview = async (file: File) => {
    try {
      const parsed = JSON.parse(await file.text()) as LessonDocument;
      setPreviewDoc(parsed);
      setPreviewMeta({
        title: parsed.title || file.name,
        status: 'Uncommitted Upload',
        revision: parsed.revision || 1,
      });
      setPreviewLevel(parsed.levels?.[0]?.level ?? 'beginner');
      setPreviewOpen(true);
    } catch {
      setLessonError(`Could not parse '${file.name}' for preview.`);
    }
  };

  const openStoredLessonPreview = async (lesson: AdminLessonSummary) => {
    setPreviewOpen(true);
    setPreviewLoading(true);
    setPreviewDoc(null);
    setPreviewMeta({ title: lesson.title, status: lesson.status, revision: lesson.revision });
    try {
      const detail: AdminLessonDetail = await fetchAdminLessonDetail(lesson.id);
      setPreviewDoc(detail.document);
      setPreviewLevel(detail.document.levels?.[0]?.level ?? 'beginner');
    } catch (err) {
      setPreviewOpen(false);
      setToastMsg(err instanceof Error ? err.message : 'Failed to load lesson preview.');
    } finally {
      setPreviewLoading(false);
    }
  };

  const handlePublishLesson = async (lesson: AdminLessonSummary) => {
    setPublishingId(lesson.id);
    try {
      const published = await publishAdminLesson(lesson.id);
      setToastMsg(`Published '${published.title}' (Rev ${published.revision}) as the active lesson.`);
      await Promise.all([loadAdminLessons(), loadCatalogStats()]);
    } catch (err) {
      setToastMsg(err instanceof Error ? err.message : 'Failed to publish lesson.');
    } finally {
      setPublishingId(null);
    }
  };

  const isUniversalPreview = Boolean(
    previewDoc && (previewDoc.schemaVersion === '3.0' || !previewDoc.levels || previewDoc.levels.length === 0),
  );
  const activePreviewLevelData = !isUniversalPreview
    ? (previewDoc?.levels?.find((l) => l.level === previewLevel) ?? previewDoc?.levels?.[0] ?? null)
    : null;

  return (
    <div className="library-page">
      <header className="page-header">
        <div>
          <h1>Admin</h1>
          <p className="page-subtitle">
            Manage Access ID accounts, master catalog imports, lesson validation, drafts, and publishing.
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
          <Database size={16} />
          <span>Content Management</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'projects'}
          className={`admin-tab ${activeTab === 'projects' ? 'active' : ''}`}
          onClick={() => setActiveTab('projects')}
        >
          <FolderGit2 size={16} />
          <span>Project Management</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'prompts'}
          className={`admin-tab ${activeTab === 'prompts' ? 'active' : ''}`}
          onClick={() => setActiveTab('prompts')}
        >
          <Sparkles size={16} />
          <span>Assessment Prompts</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'analytics'}
          className={`admin-tab ${activeTab === 'analytics' ? 'active' : ''}`}
          onClick={() => setActiveTab('analytics')}
        >
          <BarChart3 size={16} />
          <span>Learning Analytics</span>
        </button>
      </div>

      {activeTab === 'projects' ? (
        <ProjectManagementAdmin onNotify={(msg) => setToastMsg(msg)} />
      ) : activeTab === 'prompts' ? (
        <AssessmentPromptsAdmin />
      ) : activeTab === 'analytics' ? (
        <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
          <div className="admin-tabs" role="tablist" aria-label="Analytics views">
            <button
              type="button"
              role="tab"
              aria-selected={analyticsSubTab === 'knowledge'}
              className={`admin-tab ${analyticsSubTab === 'knowledge' ? 'active' : ''}`}
              onClick={() => setAnalyticsSubTab('knowledge')}
            >
              <Database size={15} /> Knowledge Library
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={analyticsSubTab === 'projects'}
              className={`admin-tab ${analyticsSubTab === 'projects' ? 'active' : ''}`}
              onClick={() => setAnalyticsSubTab('projects')}
            >
              <FolderGit2 size={15} /> AI Project Lab
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={analyticsSubTab === 'assessments'}
              className={`admin-tab ${analyticsSubTab === 'assessments' ? 'active' : ''}`}
              onClick={() => setAnalyticsSubTab('assessments')}
            >
              <BarChart3 size={15} /> Independent Assessments
            </button>
          </div>
          {analyticsSubTab === 'knowledge' ? (
            <Suspense fallback={<LoadingState label="Loading Learning Analytics..." />}>
              <LearningAnalyticsPanel />
            </Suspense>
          ) : analyticsSubTab === 'projects' ? (
            <Suspense fallback={<LoadingState label="Loading AI Project Lab Analytics..." />}>
              <ProjectAnalyticsPanel />
            </Suspense>
          ) : (
            <AdminAssessmentSummariesPanel />
          )}
        </div>
      ) : activeTab === 'users' ? (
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
              {ACCESS_ID_HINT} Stored strictly as an HMAC-SHA256 hash and never displayed again after creation.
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
                          <td className="col-actions" style={{ position: 'relative' }}>
                            <div style={{ display: 'inline-flex', alignItems: 'center', gap: '0.35rem' }}>
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm"
                                disabled={isBusy}
                                onClick={() => openReplaceModal(user)}
                                title="Manually replace Access ID and revoke existing sessions"
                              >
                                <KeyRound size={13} />
                                Replace ID
                              </button>
                              <button
                                type="button"
                                className="btn btn-secondary btn-sm btn-icon"
                                disabled={isBusy}
                                aria-label={`More actions for ${user.displayName}`}
                                aria-expanded={openMenuUserId === user.id}
                                onClick={() =>
                                  setOpenMenuUserId((prev) => (prev === user.id ? null : user.id))
                                }
                              >
                                <MoreVertical size={15} />
                              </button>
                            </div>
                            {openMenuUserId === user.id ? (
                              <div
                                role="menu"
                                style={{
                                  position: 'absolute',
                                  right: '0.85rem',
                                  top: 'calc(100% - 0.25rem)',
                                  zIndex: 30,
                                  minWidth: 215,
                                  background: 'var(--color-surface)',
                                  border: '1px solid var(--color-border-strong)',
                                  borderRadius: 'var(--radius-md)',
                                  boxShadow: 'var(--shadow-md)',
                                  padding: '0.35rem',
                                  display: 'flex',
                                  flexDirection: 'column',
                                  gap: '0.15rem',
                                  textAlign: 'left',
                                }}
                              >
                                <button
                                  type="button"
                                  role="menuitem"
                                  className="btn btn-ghost btn-sm"
                                  style={{ justifyContent: 'flex-start', width: '100%' }}
                                  disabled={isBusy || (isSelf && user.isActive)}
                                  onClick={() => void handleToggleStatus(user)}
                                >
                                  {user.isActive ? <UserX size={14} /> : <UserCheck size={14} />}
                                  {user.isActive ? 'Deactivate Account' : 'Reactivate Account'}
                                </button>
                                <div style={{ height: 1, background: 'var(--color-divider)', margin: '0.2rem 0.4rem' }} />
                                <button
                                  type="button"
                                  role="menuitem"
                                  className="btn btn-ghost btn-sm"
                                  style={{ justifyContent: 'flex-start', width: '100%', color: 'var(--color-warning)' }}
                                  disabled={isBusy}
                                  onClick={() => openUserDataModal(user, 'reset')}
                                >
                                  <RotateCcw size={14} />
                                  Reset Learning Data
                                </button>
                                <button
                                  type="button"
                                  role="menuitem"
                                  className="btn btn-ghost btn-sm"
                                  style={{ justifyContent: 'flex-start', width: '100%', color: 'var(--color-danger)' }}
                                  disabled={isBusy || isSelf}
                                  title={isSelf ? 'You cannot delete your own account' : undefined}
                                  onClick={() => openUserDataModal(user, 'delete')}
                                >
                                  <Trash2 size={14} />
                                  Permanently Delete User
                                </button>
                              </div>
                            ) : null}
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
          {catalogStatsError ? (
            <div className="admin-inline-error" role="alert">
              {catalogStatsError}
            </div>
          ) : null}

          <div className="stats-row">
            <StatCard
              label="Published Topics"
              value={libraryStats ? libraryStats.publishedTopics.toLocaleString() : '—'}
              subtext="Independent topics live"
              icon={<CheckCircle2 size={20} />}
              tone="mint"
            />
            <StatCard
              label="Draft Topics"
              value={libraryStats ? libraryStats.draftTopics.toLocaleString() : '—'}
              subtext="Unpublished independent topics"
              icon={<FileJson size={20} />}
              tone="peach"
            />
            <StatCard
              label="Archived Topics"
              value={libraryStats ? libraryStats.archivedTopics.toLocaleString() : '—'}
              subtext={libraryStats && libraryStats.deletedTopics > 0 ? `${libraryStats.deletedTopics} content deleted` : 'Hidden from learners'}
              icon={<AlertTriangle size={20} />}
              tone="neutral"
            />
            <StatCard
              label="Categories & Collections"
              value={libraryStats ? libraryStats.availableCategories.toLocaleString() : '—'}
              subtext={libraryStats ? `${libraryStats.availableCollections.toLocaleString()} collection(s)` : 'Loading...'}
              icon={<Layers size={20} />}
              tone="lavender"
            />
          </div>

          <div className="admin-tabs" role="tablist" aria-label="Content Management sections" style={{ flexWrap: 'wrap' }}>
            <button
              type="button"
              role="tab"
              aria-selected={contentSubTab === 'topics'}
              className={`admin-tab ${contentSubTab === 'topics' ? 'active' : ''}`}
              onClick={() => setContentSubTab('topics')}
            >
              <Database size={15} /> Manage Topics
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={contentSubTab === 'import-v2'}
              className={`admin-tab ${contentSubTab === 'import-v2' ? 'active' : ''}`}
              onClick={() => {
                setImportTargetTopicId(null);
                setContentSubTab('import-v2');
              }}
            >
              <Upload size={15} /> Import Content
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={contentSubTab === 'categories'}
              className={`admin-tab ${contentSubTab === 'categories' ? 'active' : ''}`}
              onClick={() => setContentSubTab('categories')}
            >
              <Layers size={15} /> Categories &amp; Collections
            </button>
          </div>

          <details className="card-surface" style={{ padding: '0.65rem 0.9rem', borderRadius: 'var(--radius-md)', marginBottom: '0.5rem' }}>
            <summary style={{ cursor: 'pointer', fontWeight: 600, fontSize: '0.86rem', color: 'var(--color-text-secondary)' }}>
              Advanced Administration (Legacy Imports, Audit Logs &amp; History)
            </summary>
            <div className="admin-tabs" role="tablist" aria-label="Advanced Administration tools" style={{ flexWrap: 'wrap', marginTop: '0.65rem', marginBottom: 0 }}>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'manage'}
                className={`admin-tab ${contentSubTab === 'manage' ? 'active' : ''}`}
                onClick={() => setContentSubTab('manage')}
              >
                <Send size={14} /> All Revisions
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'lifecycle'}
                className={`admin-tab ${contentSubTab === 'lifecycle' ? 'active' : ''}`}
                onClick={() => setContentSubTab('lifecycle')}
              >
                <Trash2 size={14} /> Audit &amp; Lifecycle
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'lessons'}
                className={`admin-tab ${contentSubTab === 'lessons' ? 'active' : ''}`}
                onClick={() => setContentSubTab('lessons')}
              >
                <FileJson size={14} /> Legacy V1.0 Import
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'catalog'}
                className={`admin-tab ${contentSubTab === 'catalog' ? 'active' : ''}`}
                onClick={() => setContentSubTab('catalog')}
              >
                <FileSpreadsheet size={14} /> Legacy V11 CSV
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'availability'}
                className={`admin-tab ${contentSubTab === 'availability' ? 'active' : ''}`}
                onClick={() => setContentSubTab('availability')}
              >
                <Layers size={14} /> Legacy Availability
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={contentSubTab === 'history'}
                className={`admin-tab ${contentSubTab === 'history' ? 'active' : ''}`}
                onClick={() => setContentSubTab('history')}
              >
                <History size={14} /> Import History
              </button>
            </div>
          </details>

          {contentSubTab === 'categories' ? (
            <CategoriesCollectionsPanel onNotify={(msg) => setToastMsg(msg)} />
          ) : null}

          {contentSubTab === 'lifecycle' ? (
            <ContentLifecyclePanel onNotify={(msg) => setToastMsg(msg)} />
          ) : null}

          {contentSubTab === 'topics' ? (
            <UnifiedTopicsPanel
              onNotify={(msg) => setToastMsg(msg)}
              onUpdateTopicContent={(topicId) => {
                setImportTargetTopicId(topicId);
                setContentSubTab('import-v2');
              }}
              onStatsChanged={() => void loadCatalogStats()}
            />
          ) : null}

          {contentSubTab === 'import-v2' ? (
            <ImportV2Panel
              initialUpdateTopicId={importTargetTopicId}
              onNotify={(msg) => setToastMsg(msg)}
              onImported={() => {
                void loadCatalogStats();
                void loadAdminLessons();
              }}
            />
          ) : null}

          {contentSubTab === 'catalog' ? (
            <section className="bento-card">
              <div className="bento-card-header">
                <h2>Master Catalog CSV Import (V11)</h2>
                <button
                  type="button"
                  className="btn btn-secondary"
                  onClick={() => void loadCatalogStats()}
                >
                  <RefreshCw size={14} /> Refresh Stats
                </button>
              </div>

              <div className="upload-zone">
                <Upload size={26} style={{ color: 'var(--color-lavender)' }} />
                <h3>{csvFile ? csvFile.name : 'Select OVERRIDE_Learning_Catalog_V11.csv'}</h3>
                <p>
                  Validates hierarchy, duplicate IDs, missing parents, circular references,
                  prerequisite links, column limits, and V11 baseline counts before importing
                  transactionally. Identical reimports are idempotent.
                </p>
                <input
                  ref={csvInputRef}
                  type="file"
                  accept=".csv,text/csv"
                  onChange={handleCsvFileChange}
                  className="sr-only"
                  aria-label="Upload catalog CSV file"
                />
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', justifyContent: 'center' }}>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => csvInputRef.current?.click()}
                  >
                    Choose CSV File
                  </button>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={!csvFile || catalogBusy !== null}
                    onClick={() => void handleCatalogValidate()}
                  >
                    {catalogBusy === 'validate' ? 'Validating...' : 'Validate'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={!csvFile || catalogBusy !== null}
                    onClick={() => void handleCatalogPreview()}
                  >
                    {catalogBusy === 'preview' ? 'Building Preview...' : 'Preview Diff'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={!csvFile || catalogBusy !== null}
                    onClick={() => void handleCatalogImport()}
                  >
                    {catalogBusy === 'import' ? 'Importing...' : 'Confirm Import'}
                  </button>
                </div>
              </div>

              {catalogError ? (
                <div className="admin-inline-error" role="alert" style={{ marginTop: '1rem' }}>
                  {catalogError}
                </div>
              ) : null}

              {catalogValidation ? (
                <div className="validation-panel" style={{ marginTop: '1rem' }}>
                  <div className="bento-card-header" style={{ marginBottom: 0 }}>
                    <span className={`badge ${catalogValidation.valid ? 'badge-success' : 'badge-danger'}`}>
                      {catalogValidation.valid ? 'Validation Passed' : 'Validation Failed'}
                    </span>
                    <span className="stat-subtext">
                      {catalogValidation.totalRecords.toLocaleString()} records ·{' '}
                      {catalogValidation.totalPrerequisites.toLocaleString()} prerequisite links
                    </span>
                  </div>
                  <div className="topic-meta-row">
                    {Object.entries(catalogValidation.countsByType).map(([k, v]) => (
                      <span key={k}>
                        {k}: <strong>{v.toLocaleString()}</strong>
                      </span>
                    ))}
                  </div>
                  {catalogValidation.errors.length > 0 ? (
                    <ul className="validation-list errors">
                      {catalogValidation.errors.map((e, i) => <li key={i}>{e}</li>)}
                    </ul>
                  ) : null}
                  {catalogValidation.warnings.length > 0 ? (
                    <ul className="validation-list warnings">
                      {catalogValidation.warnings.map((w, i) => <li key={i}>{w}</li>)}
                    </ul>
                  ) : null}
                </div>
              ) : null}

              {catalogPreview ? (
                <div className="validation-panel" style={{ marginTop: '1rem' }}>
                  <div className="bento-card-header" style={{ marginBottom: 0 }}>
                    <span className={`badge ${catalogPreview.valid ? 'badge-success' : 'badge-danger'}`}>
                      {catalogPreview.valid ? 'Preview Ready to Import' : 'Preview Has Issues'}
                    </span>
                    <span className="stat-subtext">
                      New: {catalogPreview.newNodes.toLocaleString()} · Unchanged:{' '}
                      {catalogPreview.unchangedNodes.toLocaleString()} · New prereqs:{' '}
                      {catalogPreview.newPrerequisites.toLocaleString()}
                    </span>
                  </div>
                  {catalogPreview.errors.length > 0 ? (
                    <ul className="validation-list errors">
                      {catalogPreview.errors.map((e, i) => <li key={i}>{e}</li>)}
                    </ul>
                  ) : null}
                  {catalogPreview.conflicts.length > 0 ? (
                    <ul className="validation-list errors">
                      {catalogPreview.conflicts.map((c, i) => <li key={i}>{c}</li>)}
                    </ul>
                  ) : null}
                  {catalogPreview.warnings.length > 0 ? (
                    <ul className="validation-list warnings">
                      {catalogPreview.warnings.map((w, i) => <li key={i}>{w}</li>)}
                    </ul>
                  ) : null}
                </div>
              ) : null}

              {catalogImportResult ? (
                <div className="validation-panel" style={{ marginTop: '1rem' }}>
                  <div className="bento-card-header" style={{ marginBottom: 0 }}>
                    <span className={`badge ${statusBadgeClass(catalogImportResult.status)}`}>
                      {catalogImportResult.status}
                    </span>
                    <strong>{catalogImportResult.message}</strong>
                  </div>
                  {catalogImportResult.errors.length > 0 ? (
                    <ul className="validation-list errors">
                      {catalogImportResult.errors.map((e, i) => <li key={i}>{e}</li>)}
                    </ul>
                  ) : null}
                  {catalogImportResult.conflicts.length > 0 ? (
                    <ul className="validation-list errors">
                      {catalogImportResult.conflicts.map((c, i) => <li key={i}>{c}</li>)}
                    </ul>
                  ) : null}
                </div>
              ) : null}
            </section>
          ) : null}

          {contentSubTab === 'lessons' ? (
            <section className="bento-card">
              <div className="bento-card-header">
                <h2>Lesson JSON Upload & Import (Content Schema V1.0)</h2>
                <span className="badge badge-lavender">Saves as Draft Only</span>
              </div>

              <div className="upload-zone">
                <FileJson size={26} style={{ color: 'var(--color-lavender)' }} />
                <h3>
                  {selectedLessonFiles.length > 0
                    ? `${selectedLessonFiles.length} file(s) selected`
                    : 'Select one or more lesson JSON files'}
                </h3>
                <p>
                  Validates against <code>lesson.schema.json</code> and live catalog semantics
                  server-side. Never executes uploaded scripts or HTML. Never auto-publishes.
                </p>
                <input
                  ref={lessonInputRef}
                  type="file"
                  accept=".json,application/json"
                  multiple
                  onChange={handleLessonFilesChange}
                  className="sr-only"
                  aria-label="Upload lesson JSON files"
                />
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap', justifyContent: 'center' }}>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => lessonInputRef.current?.click()}
                  >
                    Choose JSON File(s)
                  </button>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    disabled={selectedLessonFiles.length === 0 || lessonBusy !== null}
                    onClick={() => void handleValidateLessons()}
                  >
                    {lessonBusy === 'validate' ? 'Validating...' : 'Validate Server-Side'}
                  </button>
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={selectedLessonFiles.length === 0 || lessonBusy !== null}
                    onClick={() => void handleImportLessons()}
                  >
                    {lessonBusy === 'import' ? 'Importing...' : 'Save as Draft'}
                  </button>
                </div>
              </div>

              {selectedLessonFiles.length > 0 ? (
                <div className="revision-list" style={{ marginTop: '1rem' }}>
                  {selectedLessonFiles.map((file) => (
                    <div key={`${file.name}-${file.size}`} className="revision-item">
                      <div className="revision-info">
                        <strong>{file.name}</strong>
                        <span>{(file.size / 1024).toFixed(1)} KB</span>
                      </div>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        onClick={() => void openLocalLessonPreview(file)}
                      >
                        <Eye size={14} /> Preview
                      </button>
                    </div>
                  ))}
                </div>
              ) : null}

              {lessonError ? (
                <div className="admin-inline-error" role="alert" style={{ marginTop: '1rem' }}>
                  {lessonError}
                </div>
              ) : null}

              {lessonValidations ? (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', marginTop: '1rem' }}>
                  <h3>Server-Side Validation Results</h3>
                  {lessonValidations.map((item, idx) => (
                    <div key={`${item.fileName}-${idx}`} className="validation-panel">
                      <div className="bento-card-header" style={{ marginBottom: 0 }}>
                        <span className={`badge ${item.valid ? 'badge-success' : 'badge-danger'}`}>
                          {item.valid ? 'Valid' : 'Invalid'}
                        </span>
                        <strong>{item.fileName}</strong>
                      </div>
                      {item.summary ? (
                        <div className="topic-meta-row">
                          <span>Title: {item.summary.title}</span>
                          <span>Topic: {item.summary.topicId}</span>
                          <span>Rev: {item.summary.revision}</span>
                          <span>Levels: {item.summary.levelCount}</span>
                          <span>Sections: {item.summary.sectionCount}</span>
                          <span>Blocks: {item.summary.blockCount}</span>
                          <span>Questions: {item.summary.questionCount}</span>
                        </div>
                      ) : null}
                      {item.errors.length > 0 ? (
                        <ul className="validation-list errors">
                          {item.errors.map((err, i) => <li key={i}>{err}</li>)}
                        </ul>
                      ) : null}
                      {item.warnings.length > 0 ? (
                        <ul className="validation-list warnings">
                          {item.warnings.map((w, i) => <li key={i}>{w}</li>)}
                        </ul>
                      ) : null}
                    </div>
                  ))}
                </div>
              ) : null}

              {lessonImportResult ? (
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem', marginTop: '1rem' }}>
                  <h3>Import Results ({lessonImportResult.totalFiles} file(s))</h3>
                  <div className="data-table-wrap">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th>File</th>
                          <th>Title / Rev</th>
                          <th>Status</th>
                          <th>Message</th>
                        </tr>
                      </thead>
                      <tbody>
                        {lessonImportResult.results.map((r, idx) => (
                          <tr key={`${r.fileName}-${idx}`}>
                            <td><strong>{r.fileName}</strong></td>
                            <td>{r.title ? `${r.title} (Rev ${r.revision})` : '—'}</td>
                            <td>
                              <span className={`badge ${statusBadgeClass(r.status)}`}>{r.status}</span>
                            </td>
                            <td>
                              {r.message}
                              {r.errors.length > 0 ? (
                                <ul className="validation-list errors" style={{ marginTop: '0.25rem' }}>
                                  {r.errors.map((e, i) => <li key={i}>{e}</li>)}
                                </ul>
                              ) : null}
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              ) : null}
            </section>
          ) : null}

          {contentSubTab === 'manage' ? (
            <section className="bento-card">
              <div className="bento-card-header">
                <h2>Drafts & Published Lessons</h2>
                <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                  <select
                    className="input-field"
                    value={lessonStatusFilter}
                    onChange={(e) => setLessonStatusFilter(e.target.value)}
                    aria-label="Filter lessons by status"
                  >
                    <option value="">All statuses</option>
                    <option value="Draft">Drafts</option>
                    <option value="Published">Published</option>
                  </select>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => void loadAdminLessons()}
                    disabled={lessonsLoading}
                  >
                    <RefreshCw size={14} /> Refresh
                  </button>
                </div>
              </div>

              {lessonsLoading && !lessonsPage ? (
                <LoadingState label="Loading lessons..." />
              ) : !lessonsPage || lessonsPage.items.length === 0 ? (
                <EmptyState
                  title="No lessons imported yet"
                  description="Upload and validate a Content Schema V1.0 lesson JSON file in the Lesson Import tab to save it as a Draft."
                />
              ) : (
                <div className="data-table-wrap">
                  <table className="data-table">
                    <thead>
                      <tr>
                        <th>Topic</th>
                        <th>Rev</th>
                        <th>Levels</th>
                        <th>Status</th>
                        <th>Updated</th>
                        <th>Actions</th>
                      </tr>
                    </thead>
                    <tbody>
                      {lessonsPage.items.map((lesson) => (
                        <tr key={lesson.id}>
                          <td>
                            <strong>{lesson.title}</strong>
                            <div className="stat-subtext">
                              <code>{lesson.topicId}</code>
                            </div>
                          </td>
                          <td>{lesson.revision}</td>
                          <td>{lesson.levels.join(', ')}</td>
                          <td>
                            <span className={`badge ${statusBadgeClass(lesson.status)}`}>
                              {lesson.status}
                            </span>
                            {lesson.isActivePublished ? (
                              <span className="badge badge-lavender" style={{ marginLeft: '0.35rem' }}>
                                Active
                              </span>
                            ) : null}
                          </td>
                          <td>{new Date(lesson.updatedAtUtc).toLocaleString()}</td>
                          <td>
                            <div style={{ display: 'flex', gap: '0.4rem', flexWrap: 'wrap' }}>
                              <button
                                type="button"
                                className="btn btn-secondary"
                                onClick={() => void openStoredLessonPreview(lesson)}
                              >
                                <Eye size={13} /> Preview
                              </button>
                              {!lesson.isActivePublished ? (
                                <button
                                  type="button"
                                  className="btn btn-primary"
                                  disabled={publishingId === lesson.id}
                                  onClick={() => void handlePublishLesson(lesson)}
                                >
                                  <Send size={13} />
                                  {publishingId === lesson.id ? 'Publishing...' : 'Publish'}
                                </button>
                              ) : null}
                            </div>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>
          ) : null}

          {contentSubTab === 'availability' ? (
            <section className="bento-card">
              <div className="bento-card-header">
                <h2>Content Availability Overview</h2>
                <div style={{ display: 'flex', gap: '0.5rem', flexWrap: 'wrap' }}>
                  <input
                    type="search"
                    className="input-field"
                    placeholder="Search title, ID, track..."
                    value={availSearch}
                    onChange={(e) => {
                      setAvailSearch(e.target.value);
                      setAvailPageNum(1);
                    }}
                  />
                  <select
                    className="input-field"
                    value={availFilter}
                    onChange={(e) => {
                      setAvailFilter(e.target.value);
                      setAvailPageNum(1);
                    }}
                  >
                    <option value="">All</option>
                    <option value="Available">Available</option>
                    <option value="Coming Soon">Coming Soon</option>
                  </select>
                </div>
              </div>

              {availLoading && !availPage ? (
                <LoadingState label="Loading availability..." />
              ) : !availPage || availPage.items.length === 0 ? (
                <EmptyState
                  title="No topics found"
                  description="Import the master catalog CSV or adjust your filters."
                />
              ) : (
                <>
                  <div className="data-table-wrap">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th>Seq</th>
                          <th>Topic</th>
                          <th>Track / Module</th>
                          <th>Availability</th>
                          <th>Active Rev</th>
                          <th>Drafts</th>
                        </tr>
                      </thead>
                      <tbody>
                        {availPage.items.map((row) => (
                          <tr key={row.topicId}>
                            <td><span className="topic-seq">{row.sequence}</span></td>
                            <td>
                              <strong>{row.title}</strong>
                              <div className="stat-subtext"><code>{row.topicId}</code></div>
                            </td>
                            <td>{row.trackName} · {row.moduleName}</td>
                            <td>
                              <span className={`badge ${statusBadgeClass(row.availability)}`}>
                                {row.availability}
                              </span>
                            </td>
                            <td>{row.activePublishedRevision ?? '—'}</td>
                            <td>{row.draftCount}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  {availPage.totalCount > availPage.pageSize ? (
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: '0.75rem' }}>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        disabled={availPageNum <= 1}
                        onClick={() => setAvailPageNum((p) => Math.max(1, p - 1))}
                      >
                        Previous
                      </button>
                      <span className="stat-subtext">
                        Page {availPageNum} of {Math.ceil(availPage.totalCount / availPage.pageSize)} ({availPage.totalCount.toLocaleString()} topics)
                      </span>
                      <button
                        type="button"
                        className="btn btn-secondary"
                        disabled={availPageNum * availPage.pageSize >= availPage.totalCount}
                        onClick={() => setAvailPageNum((p) => p + 1)}
                      >
                        Next
                      </button>
                    </div>
                  ) : null}
                </>
              )}
            </section>
          ) : null}

          {contentSubTab === 'history' ? (
            <div className="bento-grid-main">
              <section className="bento-card span-8">
                <div className="bento-card-header">
                  <h2>Import History</h2>
                  <div style={{ display: 'flex', gap: '0.5rem', alignItems: 'center' }}>
                    <select
                      className="input-field"
                      value={historyTypeFilter}
                      onChange={(e) => {
                        setHistoryTypeFilter(e.target.value);
                        setHistoryPageNum(1);
                      }}
                    >
                      <option value="">All types</option>
                      <option value="Catalog">Catalog</option>
                      <option value="Lesson">Lesson</option>
                    </select>
                    <button
                      type="button"
                      className="btn btn-secondary"
                      onClick={() => void loadImportHistory()}
                    >
                      <RefreshCw size={14} /> Refresh
                    </button>
                  </div>
                </div>

                {historyLoading && !historyPage ? (
                  <LoadingState label="Loading import history..." />
                ) : !historyPage || historyPage.items.length === 0 ? (
                  <EmptyState
                    title="No imports recorded yet"
                    description="Every catalog and lesson validation/import attempt is logged here."
                  />
                ) : (
                  <div className="data-table-wrap">
                    <table className="data-table">
                      <thead>
                        <tr>
                          <th>Type</th>
                          <th>Source</th>
                          <th>Status</th>
                          <th>Processed / Failed</th>
                          <th>When</th>
                          <th>Details</th>
                        </tr>
                      </thead>
                      <tbody>
                        {historyPage.items.map((item) => (
                          <tr key={item.id}>
                            <td><span className="badge badge-neutral">{item.importType}</span></td>
                            <td><strong>{item.sourceName}</strong></td>
                            <td>
                              <span className={`badge ${statusBadgeClass(item.status)}`}>
                                {item.status}
                              </span>
                            </td>
                            <td>{item.recordsProcessed} / {item.recordsFailed}</td>
                            <td>{new Date(item.startedAtUtc).toLocaleString()}</td>
                            <td>
                              <button
                                type="button"
                                className="btn btn-secondary"
                                onClick={() => setHistoryDetail(item)}
                              >
                                View
                              </button>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </section>

              <section className="bento-card span-4">
                <div className="bento-card-header">
                  <h2>Topic Suggestions (Mock)</h2>
                  <span className="badge badge-lavender">Live</span>
                </div>
                {suggestionsLoading ? (
                  <LoadingState label="Loading topic suggestions..." />
                ) : !suggestionsPage || suggestionsPage.items.length === 0 ? (
                  <EmptyState
                    title="No topic suggestions submitted"
                    description="Learner topic suggestions will appear here for manual review. Approval never auto-generates content or modifies the master catalog."
                  />
                ) : (
                  <div className="revision-list">
                    {suggestionsPage.items.map((sug) => (
                      <div key={sug.id} className="revision-item" style={{ flexDirection: 'column', alignItems: 'stretch', gap: '0.5rem' }}>
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
                          <div className="revision-info">
                            <strong>{sug.title}</strong>
                            <span>
                              Submitted by {sug.submittedByName}
                              {sug.suggestedTrack ? ` · Track: ${sug.suggestedTrack}` : ''}
                            </span>
                          </div>
                          <span className={`badge ${sug.status === 'Approved' ? 'badge-success' : sug.status === 'Rejected' ? 'badge-danger' : 'badge-lavender'}`}>
                            {sug.status}
                          </span>
                        </div>
                        {sug.description ? <p style={{ margin: 0, fontSize: '0.88rem' }}>{sug.description}</p> : null}
                        <input
                          type="text"
                          className="input-field"
                          placeholder="Administrative note (optional)"
                          value={suggestionNotes[sug.id] ?? sug.adminNotes ?? ''}
                          onChange={(e) =>
                            setSuggestionNotes((prev) => ({ ...prev, [sug.id]: e.target.value }))
                          }
                        />
                        <div style={{ display: 'flex', gap: '0.5rem', justifyContent: 'flex-end' }}>
                          <button
                            type="button"
                            className="btn btn-secondary"
                            disabled={suggestionBusyId === sug.id}
                            onClick={() => void handleReviewSuggestion(sug.id, 'Rejected')}
                          >
                            Reject
                          </button>
                          <button
                            type="button"
                            className="btn btn-primary"
                            disabled={suggestionBusyId === sug.id}
                            onClick={() => void handleReviewSuggestion(sug.id, 'Approved')}
                          >
                            Approve
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </section>
            </div>
          ) : null}
        </>
      )}

      {/* Lesson Preview Modal */}
      <Modal
        open={previewOpen}
        title={previewMeta ? `Preview: ${previewMeta.title} (Rev ${previewMeta.revision})` : 'Lesson Preview'}
        onClose={() => setPreviewOpen(false)}
      >
        {previewLoading ? (
          <LoadingState label="Loading lesson document..." />
        ) : previewDoc && (isUniversalPreview || activePreviewLevelData) ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '1rem' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
              <div style={{ display: 'flex', gap: '0.4rem', alignItems: 'center', flexWrap: 'wrap' }}>
                <span className={`badge ${statusBadgeClass(previewMeta?.status ?? 'Draft')}`}>
                  {previewMeta?.status}
                </span>
                {isUniversalPreview ? (
                  <span className="badge badge-lavender">Universal V3.0</span>
                ) : null}
                {previewDoc.topicScope ? (
                  <span className="badge badge-neutral">{previewDoc.topicScope}</span>
                ) : null}
              </div>
              {!isUniversalPreview && previewDoc.levels && previewDoc.levels.length > 0 ? (
                <div className="difficulty-selector" role="tablist">
                  {previewDoc.levels.map((lvl) => (
                    <button
                      key={lvl.level}
                      type="button"
                      role="tab"
                      aria-selected={lvl.level === previewLevel}
                      className={`difficulty-tab ${lvl.level === previewLevel ? 'active' : ''}`}
                      onClick={() => setPreviewLevel(lvl.level)}
                    >
                      {lvl.level}
                    </button>
                  ))}
                </div>
              ) : null}
            </div>

            {flattenLevelSections(isUniversalPreview ? previewDoc : activePreviewLevelData!).map(({ section, hierarchyPath }) => (
              <div key={section.id} className="validation-panel">
                {hierarchyPath ? (
                  <div className="hierarchy-reading-path">{hierarchyPath}</div>
                ) : null}
                <h3>{section.title}</h3>
                {section.blocks.map((block) => (
                  <ContentBlockRenderer key={block.id} block={block} />
                ))}
              </div>
            ))}

            {activePreviewLevelData?.assessment ? (
              <AssessmentPanel
                assessment={activePreviewLevelData.assessment}
                levelLabel={activePreviewLevelData.level}
                isAdminPreview
              />
            ) : null}

            <details>
              <summary style={{ cursor: 'pointer', fontSize: '0.84rem', fontWeight: 600 }}>
                Raw JSON Document
              </summary>
              <pre className="preview-json" style={{ marginTop: '0.5rem' }}>
                {JSON.stringify(previewDoc, null, 2)}
              </pre>
            </details>
          </div>
        ) : null}
      </Modal>

      {/* Import History Details Modal */}
      <Modal
        open={historyDetail !== null}
        title={historyDetail ? `Import Details: ${historyDetail.sourceName}` : 'Import Details'}
        onClose={() => setHistoryDetail(null)}
      >
        {historyDetail ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.75rem' }}>
            <div className="topic-badges">
              <span className={`badge ${statusBadgeClass(historyDetail.status)}`}>
                {historyDetail.status}
              </span>
              <span className="badge badge-neutral">{historyDetail.importType}</span>
            </div>
            <p className="stat-subtext">
              Processed: {historyDetail.recordsProcessed} · Failed: {historyDetail.recordsFailed}
            </p>
            {historyDetail.contentHash ? (
              <p className="stat-subtext">
                SHA-256: <code>{historyDetail.contentHash}</code>
              </p>
            ) : null}
            <pre className="preview-json">
              {historyDetail.errorDetailsJson ?? '{}'}
            </pre>
          </div>
        ) : null}
      </Modal>

      {/* Replace Access ID Modal */}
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

      <UserDataActionModal
        open={userActionTarget !== null}
        mode={userActionMode}
        targetUser={userActionTarget}
        onClose={() => setUserActionTarget(null)}
        onCompleted={(result, targetName) => {
          if (result.operation === 'permanent_delete_user') {
            setUsers((prev) => prev.filter((u) => u.id !== result.targetUserId));
            setToastMsg(
              `Permanently deleted ${targetName} (${result.deletedCounts.totalRecords} record(s) removed, ${result.revokedSessions} session(s) revoked).`,
            );
          } else {
            setToastMsg(
              `Reset learning data for ${targetName} (${result.deletedCounts.totalRecords} record(s) cleared). Account and credentials preserved.`,
            );
          }
        }}
      />

      {toastMsg ? (
        <Toast message={toastMsg} tone="info" onDismiss={() => setToastMsg(null)} />
      ) : null}
    </div>
  );
}
