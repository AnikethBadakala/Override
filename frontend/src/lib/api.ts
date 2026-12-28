import type {
  AdminCatalogStats,
  AdminLessonDetail,
  AdminLessonSummary,
  AdminTopicAvailabilityItem,
  AdminUserSummary,
  ApiCatalogModule,
  ApiCatalogSubtopic,
  ApiCatalogTopic,
  ApiCatalogTopicDetail,
  ApiCatalogTrack,
  AppRole,
  BulkLessonImportResponse,
  CatalogImportResponse,
  CatalogPreviewResponse,
  CatalogValidationResponse,
  CurrentUser,
  HealthResponse,
  ImportHistoryItem,
  LessonImportOutcomeItem,
  LearnerCatalogStats,
  LearnerLessonResponse,
  PagedResponse,
  ReadinessResponse,
  ReplaceAccessIdResponse,
  ServerLessonValidationItem,
  UpdateProfileInput,
  UserProfile,
  AchievementItem,
  AssessmentAttemptSummary,
  AssessmentSubmitResult,
  BookmarkItem,
  DashboardSummary,
  DifficultyLevel,
  PersonalNoteItem,
  RevisionListResponse,
  RoadmapDetail,
  RoadmapSummary,
  TopicProgressDetail,
  TopicProgressSummary,
  TopicSuggestionItem,
  AdminCategoryItem,
  AdminCollectionItem,
  AdminTopicItem,
  LibraryOverview,
  LibraryTopicCard,
  V2LessonValidationItem,
} from '../types';

// In production, default to same-origin relative requests (proxied by Cloudflare Pages Function /api/*).
// In local development, Vite proxies /api/* to http://localhost:5180 (see vite.config.ts).
export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL || '').replace(/\/+$/, '');

// Must match backend AuthConstants.CsrfHeaderName / AuthConstants.CsrfHeaderValue.
export const CSRF_HEADER_NAME = 'X-Override-Requested-With';
export const CSRF_HEADER_VALUE = '1';

const SAFE_HTTP_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);

function isSameOriginUrl(url: URL, expectedOrigin: string): boolean {
  try {
    return url.origin === new URL(expectedOrigin).origin;
  } catch {
    return false;
  }
}

/**
 * Resolves a request target strictly against the trusted OVERRIDE API base URL.
 * Throws if an external/untrusted URL is supplied so credentials and CSRF headers never leak.
 */
export function resolveTrustedApiUrl(path: string): string {
  if (path.startsWith('/') && !path.startsWith('//')) {
    return `${API_BASE_URL}${path}`;
  }

  let parsed: URL;
  try {
    parsed = new URL(path);
  } catch {
    throw new Error(`Invalid API path: ${path}`);
  }

  const matchesConfiguredBase =
    API_BASE_URL.length > 0 && isSameOriginUrl(parsed, API_BASE_URL);
  const matchesWindowOrigin =
    typeof window !== 'undefined' &&
    Boolean(window.location?.origin) &&
    isSameOriginUrl(parsed, window.location.origin);

  if (!matchesConfiguredBase && !matchesWindowOrigin) {
    throw new Error(`Refusing to send authenticated request to untrusted origin: ${parsed.origin}`);
  }

  return parsed.toString();
}

/**
 * Centralized authenticated fetch wrapper for all OVERRIDE API requests.
 * Automatically attaches credentials and required CSRF protection header for state-changing methods,
 * preserves caller headers without allowing CSRF header removal, and preserves FormData multipart boundaries.
 */
export function apiFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const url = resolveTrustedApiUrl(path);
  const method = (init.method ?? 'GET').toUpperCase();
  const headers = new Headers(init.headers);

  if (!headers.has('Accept')) {
    headers.set('Accept', 'application/json');
  }

  const isFormData = typeof FormData !== 'undefined' && init.body instanceof FormData;
  if (isFormData) {
    // Let the browser generate the multipart boundary automatically.
    headers.delete('Content-Type');
  } else if (init.body !== undefined && init.body !== null && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  if (!SAFE_HTTP_METHODS.has(method)) {
    // Enforce mandatory CSRF header after copying caller headers so it cannot be stripped.
    headers.set(CSRF_HEADER_NAME, CSRF_HEADER_VALUE);
  }

  return fetch(url, {
    ...init,
    method,
    headers,
    credentials: 'include',
  });
}

export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

async function parseErrorMessage(response: Response): Promise<string> {
  if (response.status === 429) {
    return 'Too many login attempts. Please wait a minute and try again.';
  }
  let parsedJson = false;
  try {
    const contentType = response.headers.get('content-type') ?? '';
    if (contentType.includes('application/json') || contentType.includes('+json')) {
      const body = (await response.json()) as {
        title?: string;
        detail?: string;
        errors?: Record<string, string[]>;
      };
      parsedJson = true;
      if (body.errors) {
        const firstError = Object.values(body.errors).flat()[0];
        if (firstError) return firstError;
      }
      if (body.detail || body.title) {
        return body.detail || body.title || `Request failed with status ${response.status}.`;
      }
    }
  } catch {
    // Fallback below
  }
  if (response.status === 401) {
    return 'Your session is missing or expired. Please sign in with your Access ID.';
  }
  if (response.status === 403) {
    return parsedJson
      ? 'You do not have permission to perform this action.'
      : 'Request was blocked (HTTP 403) before reaching the API. A proxy or firewall rule may have rejected the request body — try Storage Upload if enabled.';
  }
  return `Request failed with status ${response.status}.`;
}

async function requestJson<T>(
  path: string,
  options: {
    method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
    body?: unknown;
    signal?: AbortSignal;
  } = {},
): Promise<T> {
  const method = options.method ?? 'GET';
  const response = await apiFetch(path, {
    method,
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
    signal: options.signal,
  });

  if (!response.ok) {
    throw new ApiError(response.status, await parseErrorMessage(response));
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export function fetchHealth(signal?: AbortSignal): Promise<HealthResponse> {
  return requestJson<HealthResponse>('/api/health', { signal });
}

export function fetchReadiness(signal?: AbortSignal): Promise<ReadinessResponse> {
  return requestJson<ReadinessResponse>('/api/health/ready', { signal });
}

export function loginWithAccessId(accessId: string): Promise<CurrentUser> {
  return requestJson<CurrentUser>('/api/auth/login', {
    method: 'POST',
    body: { accessId },
  });
}

export function logoutSession(): Promise<void> {
  return requestJson<void>('/api/auth/logout', { method: 'POST' });
}

export function fetchCurrentUser(signal?: AbortSignal): Promise<CurrentUser> {
  return requestJson<CurrentUser>('/api/me', { signal });
}

export function fetchMyProfile(signal?: AbortSignal): Promise<UserProfile> {
  return requestJson<UserProfile>('/api/me/profile', { signal });
}

export function updateMyProfile(input: UpdateProfileInput): Promise<UserProfile> {
  return requestJson<UserProfile>('/api/me/profile', {
    method: 'PUT',
    body: input,
  });
}

export function pingAdmin(
  signal?: AbortSignal,
): Promise<{ status: string; area: string; userId: string; verifiedAtUtc: string }> {
  return requestJson('/api/admin/ping', { signal });
}

export function fetchAdminUsers(signal?: AbortSignal): Promise<AdminUserSummary[]> {
  return requestJson<AdminUserSummary[]>('/api/admin/users', { signal });
}

export function createAdminUser(
  displayName: string,
  accessId: string,
  role: AppRole,
): Promise<AdminUserSummary> {
  return requestJson<AdminUserSummary>('/api/admin/users', {
    method: 'POST',
    body: { displayName, accessId, role },
  });
}

export function replaceUserAccessId(
  userId: string,
  accessId: string,
): Promise<ReplaceAccessIdResponse> {
  return requestJson<ReplaceAccessIdResponse>(
    `/api/admin/users/${userId}/access-id`,
    {
      method: 'PUT',
      body: { accessId },
    },
  );
}

export function updateUserStatus(
  userId: string,
  isActive: boolean,
): Promise<{ user: AdminUserSummary; revokedSessions: number }> {
  return requestJson(`/api/admin/users/${userId}/status`, {
    method: 'PATCH',
    body: { isActive },
  });
}

async function requestFormData<T>(
  path: string,
  formData: FormData,
  signal?: AbortSignal,
): Promise<{ status: number; data: T }> {
  const response = await apiFetch(path, {
    method: 'POST',
    body: formData,
    signal,
  });

  if (response.status >= 500 || response.status === 401 || response.status === 403 || response.status === 413) {
    throw new ApiError(response.status, await parseErrorMessage(response));
  }

  const data = (await response.json()) as T;
  return { status: response.status, data };
}

function buildQuery(params: Record<string, string | number | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && String(value).trim() !== '') {
      search.set(key, String(value));
    }
  }
  const qs = search.toString();
  return qs ? `?${qs}` : '';
}

// Learner Catalog APIs
export function fetchCatalogStats(signal?: AbortSignal): Promise<LearnerCatalogStats> {
  return requestJson<LearnerCatalogStats>('/api/catalog/stats', { signal });
}

export function fetchCatalogTracks(signal?: AbortSignal): Promise<ApiCatalogTrack[]> {
  return requestJson<ApiCatalogTrack[]>('/api/catalog/tracks', { signal });
}

export function fetchTrackModules(
  trackId: string,
  page = 1,
  pageSize = 25,
  signal?: AbortSignal,
): Promise<PagedResponse<ApiCatalogModule>> {
  return requestJson<PagedResponse<ApiCatalogModule>>(
    `/api/catalog/tracks/${encodeURIComponent(trackId)}/modules${buildQuery({ page, pageSize })}`,
    { signal },
  );
}

export function fetchModuleTopics(
  moduleId: string,
  options: { availability?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<ApiCatalogTopic>> {
  return requestJson<PagedResponse<ApiCatalogTopic>>(
    `/api/catalog/modules/${encodeURIComponent(moduleId)}/topics${buildQuery({
      availability: options.availability,
      page: options.page ?? 1,
      pageSize: options.pageSize ?? 25,
    })}`,
    { signal },
  );
}

export function fetchTopicSubtopics(
  topicId: string,
  page = 1,
  pageSize = 50,
  signal?: AbortSignal,
): Promise<PagedResponse<ApiCatalogSubtopic>> {
  return requestJson<PagedResponse<ApiCatalogSubtopic>>(
    `/api/catalog/topics/${encodeURIComponent(topicId)}/subtopics${buildQuery({ page, pageSize })}`,
    { signal },
  );
}

export function fetchTopicDetail(
  topicId: string,
  signal?: AbortSignal,
): Promise<ApiCatalogTopicDetail> {
  return requestJson<ApiCatalogTopicDetail>(
    `/api/catalog/topics/${encodeURIComponent(topicId)}`,
    { signal },
  );
}

export function searchCatalog(
  params: {
    q?: string;
    trackId?: string;
    moduleId?: string;
    availability?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<PagedResponse<ApiCatalogTopic>> {
  return requestJson<PagedResponse<ApiCatalogTopic>>(
    `/api/catalog/search${buildQuery({
      q: params.q,
      trackId: params.trackId,
      moduleId: params.moduleId,
      availability: params.availability,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 25,
    })}`,
    { signal },
  );
}

// Learner Published Lesson API
export function fetchPublishedLessonByTopic(
  topicId: string,
  signal?: AbortSignal,
): Promise<LearnerLessonResponse> {
  return requestJson<LearnerLessonResponse>(
    `/api/lessons/topic/${encodeURIComponent(topicId)}`,
    { signal },
  );
}

// Admin Catalog & Lesson APIs
export function fetchAdminCatalogStats(signal?: AbortSignal): Promise<AdminCatalogStats> {
  return requestJson<AdminCatalogStats>('/api/admin/catalog/stats', { signal });
}

export function fetchAdminCatalogAvailability(
  params: { search?: string; availability?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<AdminTopicAvailabilityItem>> {
  return requestJson<PagedResponse<AdminTopicAvailabilityItem>>(
    `/api/admin/catalog/availability${buildQuery({
      search: params.search,
      availability: params.availability,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 25,
    })}`,
    { signal },
  );
}

export async function validateCatalogCsv(file: File): Promise<CatalogValidationResponse> {
  const form = new FormData();
  form.append('file', file);
  const { data } = await requestFormData<CatalogValidationResponse>(
    '/api/admin/catalog/validate',
    form,
  );
  return data;
}

export async function previewCatalogCsv(file: File): Promise<CatalogPreviewResponse> {
  const form = new FormData();
  form.append('file', file);
  const { data } = await requestFormData<CatalogPreviewResponse>(
    '/api/admin/catalog/preview',
    form,
  );
  return data;
}

export async function importCatalogCsv(
  file: File,
): Promise<{ status: number; data: CatalogImportResponse }> {
  const form = new FormData();
  form.append('file', file);
  return requestFormData<CatalogImportResponse>('/api/admin/catalog/import', form);
}

export function fetchImportHistory(
  params: { type?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<ImportHistoryItem>> {
  return requestJson<PagedResponse<ImportHistoryItem>>(
    `/api/admin/imports${buildQuery({
      type: params.type,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 25,
    })}`,
    { signal },
  );
}

export async function validateLessonFiles(
  files: File[],
): Promise<{ results: ServerLessonValidationItem[] }> {
  const form = new FormData();
  for (const file of files) {
    form.append('files', file);
  }
  const { data } = await requestFormData<{ results: ServerLessonValidationItem[] }>(
    '/api/admin/lessons/validate',
    form,
  );
  return data;
}

export async function importLessonFiles(files: File[]): Promise<BulkLessonImportResponse> {
  const form = new FormData();
  for (const file of files) {
    form.append('files', file);
  }
  const { data } = await requestFormData<BulkLessonImportResponse>(
    '/api/admin/lessons/import',
    form,
  );
  return data;
}

export function fetchAdminLessons(
  params: { status?: string; topicId?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<AdminLessonSummary>> {
  return requestJson<PagedResponse<AdminLessonSummary>>(
    `/api/admin/lessons${buildQuery({
      status: params.status,
      topicId: params.topicId,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 50,
    })}`,
    { signal },
  );
}

export function fetchAdminLessonDetail(
  lessonId: string,
  signal?: AbortSignal,
): Promise<AdminLessonDetail> {
  return requestJson<AdminLessonDetail>(
    `/api/admin/lessons/${encodeURIComponent(lessonId)}`,
    { signal },
  );
}

export function publishAdminLesson(lessonId: string): Promise<AdminLessonSummary> {
  return requestJson<AdminLessonSummary>(
    `/api/admin/lessons/${encodeURIComponent(lessonId)}/publish`,
    { method: 'POST' },
  );
}

// =========================================================
// Phase 5 Learning APIs
// =========================================================

function getLocalDateContext(): { localDate: string; tzOffsetMinutes: number } {
  const now = new Date();
  const year = now.getFullYear();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return {
    localDate: `${year}-${month}-${day}`,
    tzOffsetMinutes: now.getTimezoneOffset(),
  };
}

export function fetchLearningDashboard(signal?: AbortSignal): Promise<DashboardSummary> {
  const ctx = getLocalDateContext();
  return requestJson<DashboardSummary>(
    `/api/learning/dashboard${buildQuery({ localDate: ctx.localDate, tzOffsetMinutes: ctx.tzOffsetMinutes })}`,
    { signal },
  );
}

export function fetchMyProgress(signal?: AbortSignal): Promise<TopicProgressSummary[]> {
  return requestJson<TopicProgressSummary[]>('/api/learning/progress', { signal });
}

export function fetchTopicProgress(
  topicId: string,
  level: DifficultyLevel,
  revision?: number,
  signal?: AbortSignal,
): Promise<TopicProgressDetail> {
  return requestJson<TopicProgressDetail>(
    `/api/learning/progress/${encodeURIComponent(topicId)}${buildQuery({ level, revision })}`,
    { signal },
  );
}

export function toggleSectionProgress(
  topicId: string,
  sectionId: string,
  difficultyLevel: DifficultyLevel,
  lessonRevision: number,
  isCompleted: boolean,
): Promise<{
  topicId: string;
  difficultyLevel: string;
  lessonRevision: number;
  sectionId: string;
  isCompleted: boolean;
  xpAwarded: number;
  topicMasteredNow?: boolean;
}> {
  const ctx = getLocalDateContext();
  return requestJson(
    `/api/learning/progress/${encodeURIComponent(topicId)}/sections/${encodeURIComponent(sectionId)}`,
    {
      method: 'PUT',
      body: {
        difficultyLevel,
        lessonRevision,
        isCompleted,
        localDate: ctx.localDate,
        tzOffsetMinutes: ctx.tzOffsetMinutes,
      },
    },
  );
}

export function toggleObjectiveProgress(
  topicId: string,
  objectiveIndex: number,
  difficultyLevel: DifficultyLevel,
  lessonRevision: number,
  isCompleted: boolean,
): Promise<{ isCompleted: boolean }> {
  return requestJson(
    `/api/learning/progress/${encodeURIComponent(topicId)}/objectives/${objectiveIndex}`,
    {
      method: 'PUT',
      body: { difficultyLevel, lessonRevision, isCompleted },
    },
  );
}

export function saveLearningPosition(
  topicId: string,
  difficultyLevel: DifficultyLevel,
  lessonRevision: number,
  sectionId: string,
): Promise<void> {
  return requestJson<void>(
    `/api/learning/progress/${encodeURIComponent(topicId)}/position`,
    {
      method: 'PUT',
      body: { difficultyLevel, lessonRevision, sectionId },
    },
  );
}

export function submitAssessment(
  topicId: string,
  difficultyLevel: DifficultyLevel,
  lessonRevision: number,
  answers: Record<string, number>,
): Promise<AssessmentSubmitResult> {
  const ctx = getLocalDateContext();
  return requestJson<AssessmentSubmitResult>(
    `/api/learning/assessments/${encodeURIComponent(topicId)}/submit`,
    {
      method: 'POST',
      body: {
        difficultyLevel,
        lessonRevision,
        answers,
        localDate: ctx.localDate,
        tzOffsetMinutes: ctx.tzOffsetMinutes,
      },
    },
  );
}

export function fetchAssessmentHistory(
  page = 1,
  pageSize = 20,
  signal?: AbortSignal,
): Promise<PagedResponse<AssessmentAttemptSummary>> {
  return requestJson<PagedResponse<AssessmentAttemptSummary>>(
    `/api/learning/assessments/history${buildQuery({ page, pageSize })}`,
    { signal },
  );
}

export function fetchBookmarks(signal?: AbortSignal): Promise<BookmarkItem[]> {
  return requestJson<BookmarkItem[]>('/api/learning/bookmarks', { signal });
}

export function addBookmark(topicId: string): Promise<BookmarkItem> {
  return requestJson<BookmarkItem>(
    `/api/learning/bookmarks/${encodeURIComponent(topicId)}`,
    { method: 'POST' },
  );
}

export function removeBookmark(topicId: string): Promise<void> {
  return requestJson<void>(
    `/api/learning/bookmarks/${encodeURIComponent(topicId)}`,
    { method: 'DELETE' },
  );
}

export function fetchNotes(topicId?: string, signal?: AbortSignal): Promise<PersonalNoteItem[]> {
  return requestJson<PersonalNoteItem[]>(
    `/api/learning/notes${buildQuery({ topicId })}`,
    { signal },
  );
}

export function createNote(
  topicId: string,
  content: string,
  sectionId?: string | null,
): Promise<PersonalNoteItem> {
  return requestJson<PersonalNoteItem>('/api/learning/notes', {
    method: 'POST',
    body: { topicId, content, sectionId: sectionId ?? null },
  });
}

export function updateNote(
  noteId: string,
  content: string,
  sectionId?: string | null,
): Promise<PersonalNoteItem> {
  return requestJson<PersonalNoteItem>(
    `/api/learning/notes/${encodeURIComponent(noteId)}`,
    {
      method: 'PUT',
      body: { content, sectionId },
    },
  );
}

export function deleteNote(noteId: string): Promise<void> {
  return requestJson<void>(
    `/api/learning/notes/${encodeURIComponent(noteId)}`,
    { method: 'DELETE' },
  );
}

export function fetchRoadmaps(signal?: AbortSignal): Promise<RoadmapSummary[]> {
  return requestJson<RoadmapSummary[]>('/api/learning/roadmaps', { signal });
}

export function fetchRoadmapDetail(roadmapId: string, signal?: AbortSignal): Promise<RoadmapDetail> {
  return requestJson<RoadmapDetail>(
    `/api/learning/roadmaps/${encodeURIComponent(roadmapId)}`,
    { signal },
  );
}

export function enrollRoadmap(roadmapId: string): Promise<{ roadmapId: string; isEnrolled: boolean }> {
  return requestJson(`/api/learning/roadmaps/${encodeURIComponent(roadmapId)}/enroll`, {
    method: 'POST',
  });
}

export function leaveRoadmap(roadmapId: string): Promise<void> {
  return requestJson<void>(`/api/learning/roadmaps/${encodeURIComponent(roadmapId)}/enroll`, {
    method: 'DELETE',
  });
}

export function fetchRevisions(signal?: AbortSignal): Promise<RevisionListResponse> {
  return requestJson<RevisionListResponse>('/api/learning/revisions', { signal });
}

export function completeRevision(
  revisionId: string,
  rating: 'again' | 'hard' | 'good' | 'easy',
): Promise<{
  id: string;
  nextDueAtUtc: string;
  intervalDays: number;
  easeFactor: number;
  repetitionCount: number;
  xpAwarded: number;
}> {
  const ctx = getLocalDateContext();
  return requestJson(`/api/learning/revisions/${encodeURIComponent(revisionId)}/complete`, {
    method: 'POST',
    body: { rating, localDate: ctx.localDate, tzOffsetMinutes: ctx.tzOffsetMinutes },
  });
}

export function fetchAchievements(signal?: AbortSignal): Promise<AchievementItem[]> {
  const ctx = getLocalDateContext();
  return requestJson<AchievementItem[]>(
    `/api/learning/achievements${buildQuery({ localDate: ctx.localDate, tzOffsetMinutes: ctx.tzOffsetMinutes })}`,
    { signal },
  );
}

export function fetchMySuggestions(signal?: AbortSignal): Promise<TopicSuggestionItem[]> {
  return requestJson<TopicSuggestionItem[]>('/api/learning/suggestions', { signal });
}

export function createSuggestion(
  title: string,
  description?: string,
  suggestedTrack?: string,
): Promise<TopicSuggestionItem> {
  return requestJson<TopicSuggestionItem>('/api/learning/suggestions', {
    method: 'POST',
    body: { title, description: description ?? '', suggestedTrack: suggestedTrack ?? null },
  });
}

export function fetchAdminSuggestions(
  params: { status?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<TopicSuggestionItem>> {
  return requestJson<PagedResponse<TopicSuggestionItem>>(
    `/api/admin/suggestions${buildQuery({
      status: params.status,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 25,
    })}`,
    { signal },
  );
}

export function reviewAdminSuggestion(
  id: string,
  status: 'Pending' | 'Approved' | 'Rejected' | 'Implemented',
  adminNotes?: string,
): Promise<TopicSuggestionItem> {
  return requestJson<TopicSuggestionItem>(
    `/api/admin/suggestions/${encodeURIComponent(id)}`,
    {
      method: 'PATCH',
      body: { status, adminNotes: adminNotes ?? null },
    },
  );
}

// =========================================================
// Independent Knowledge Library APIs (V2.0)
// =========================================================

export function fetchLibraryOverview(signal?: AbortSignal): Promise<LibraryOverview> {
  return requestJson<LibraryOverview>('/api/library/overview', { signal });
}

export function fetchLibraryTopics(
  params: {
    q?: string;
    categoryId?: string;
    collectionId?: string;
    tag?: string;
    sort?: 'order' | 'recent' | 'updated';
    page?: number;
    pageSize?: number;
  } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<LibraryTopicCard>> {
  return requestJson<PagedResponse<LibraryTopicCard>>(
    `/api/library/topics${buildQuery({
      q: params.q,
      categoryId: params.categoryId,
      collectionId: params.collectionId,
      tag: params.tag,
      sort: params.sort,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 24,
    })}`,
    { signal },
  );
}

export function fetchAdminCategories(
  includeArchived = false,
  signal?: AbortSignal,
): Promise<AdminCategoryItem[]> {
  return requestJson<AdminCategoryItem[]>(
    `/api/admin/categories${buildQuery({ includeArchived: includeArchived ? 'true' : undefined })}`,
    { signal },
  );
}

export function createAdminCategory(payload: {
  name: string;
  description?: string | null;
  displayOrder?: number;
}): Promise<AdminCategoryItem> {
  return requestJson<AdminCategoryItem>('/api/admin/categories', {
    method: 'POST',
    body: payload,
  });
}

export function updateAdminCategory(
  id: string,
  payload: { name: string; description?: string | null; displayOrder?: number },
): Promise<AdminCategoryItem> {
  return requestJson<AdminCategoryItem>(`/api/admin/categories/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: payload,
  });
}

export function reorderAdminCategories(orderedIds: string[]): Promise<void> {
  return requestJson<void>('/api/admin/categories/reorder', {
    method: 'POST',
    body: { orderedIds },
  });
}

export function archiveAdminCategory(
  id: string,
  isArchived: boolean,
  confirm = false,
): Promise<{ id: string; isArchived: boolean }> {
  return requestJson(`/api/admin/categories/${encodeURIComponent(id)}/archive`, {
    method: 'PATCH',
    body: { isArchived, confirm },
  });
}

export function fetchAdminCollections(
  params: { categoryId?: string; includeArchived?: boolean } = {},
  signal?: AbortSignal,
): Promise<AdminCollectionItem[]> {
  return requestJson<AdminCollectionItem[]>(
    `/api/admin/collections${buildQuery({
      categoryId: params.categoryId,
      includeArchived: params.includeArchived ? 'true' : undefined,
    })}`,
    { signal },
  );
}

export function createAdminCollection(payload: {
  categoryId: string;
  name: string;
  description?: string | null;
  displayOrder?: number;
}): Promise<AdminCollectionItem> {
  return requestJson<AdminCollectionItem>('/api/admin/collections', {
    method: 'POST',
    body: payload,
  });
}

export function updateAdminCollection(
  id: string,
  payload: { categoryId: string; name: string; description?: string | null; displayOrder?: number },
): Promise<AdminCollectionItem> {
  return requestJson<AdminCollectionItem>(`/api/admin/collections/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: payload,
  });
}

export function reorderAdminCollections(orderedIds: string[]): Promise<void> {
  return requestJson<void>('/api/admin/collections/reorder', {
    method: 'POST',
    body: { orderedIds },
  });
}

export function archiveAdminCollection(
  id: string,
  isArchived: boolean,
  confirm = false,
): Promise<{ id: string; isArchived: boolean }> {
  return requestJson(`/api/admin/collections/${encodeURIComponent(id)}/archive`, {
    method: 'PATCH',
    body: { isArchived, confirm },
  });
}

export function fetchAdminLibraryStats(signal?: AbortSignal): Promise<import('../types').AdminLibraryStats> {
  return requestJson('/api/admin/library-stats', { signal });
}

export function fetchAdminTopics(
  params: {
    search?: string;
    categoryId?: string;
    collectionId?: string;
    status?: string;
    includeArchived?: boolean;
    includeDeleted?: boolean;
    page?: number;
    pageSize?: number;
  } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<AdminTopicItem>> {
  return requestJson<PagedResponse<AdminTopicItem>>(
    `/api/admin/topics${buildQuery({
      search: params.search,
      categoryId: params.categoryId,
      collectionId: params.collectionId,
      status: params.status,
      includeArchived: params.includeArchived ? 'true' : undefined,
      includeDeleted: params.includeDeleted ? 'true' : undefined,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 50,
    })}`,
    { signal },
  );
}

export function createAdminTopic(payload: {
  categoryId: string;
  collectionId?: string | null;
  title: string;
  description?: string | null;
  tags?: string[];
  displayOrder?: number;
  topicScope?: string | null;
}): Promise<{ topic: AdminTopicItem; duplicateWarning: string | null }> {
  return requestJson('/api/admin/topics', {
    method: 'POST',
    body: payload,
  });
}

export function updateAdminTopic(
  id: string,
  payload: {
    categoryId: string;
    collectionId?: string | null;
    title: string;
    description?: string | null;
    tags?: string[];
    displayOrder?: number;
    topicScope?: string | null;
  },
): Promise<AdminTopicItem> {
  return requestJson<AdminTopicItem>(`/api/admin/topics/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: payload,
  });
}

export function reorderAdminTopics(orderedIds: string[]): Promise<void> {
  return requestJson<void>('/api/admin/topics/reorder', {
    method: 'POST',
    body: { orderedIds },
  });
}

export function archiveAdminTopic(
  id: string,
  isArchived: boolean,
): Promise<{ id: string; isArchived: boolean }> {
  return requestJson(`/api/admin/topics/${encodeURIComponent(id)}/archive`, {
    method: 'PATCH',
    body: { isArchived },
  });
}

export async function validateLessonFilesV2(
  files: File[],
  targetTopicId?: string,
): Promise<{ results: V2LessonValidationItem[] }> {
  const form = new FormData();
  for (const file of files) {
    form.append('files', file);
  }
  if (targetTopicId) {
    form.append('targetTopicId', targetTopicId);
  }
  const { data } = await requestFormData<{ results: V2LessonValidationItem[] }>(
    '/api/admin/lessons/v2/validate',
    form,
  );
  return data;
}

export async function importNewTopicsV2(
  files: File[],
  categoryId: string,
  collectionId: string | null,
  confirmDuplicate: boolean,
): Promise<BulkLessonImportResponse> {
  const form = new FormData();
  for (const file of files) {
    form.append('files', file);
  }
  form.append('categoryId', categoryId);
  if (collectionId) {
    form.append('collectionId', collectionId);
  }
  form.append('confirmDuplicate', String(confirmDuplicate));
  const { data } = await requestFormData<BulkLessonImportResponse>(
    '/api/admin/lessons/v2/import-new',
    form,
  );
  return data;
}

export async function importTopicRevisionV2(
  file: File,
  topicId: string,
): Promise<{ status: number; data: LessonImportOutcomeItem }> {
  const form = new FormData();
  form.append('file', file);
  form.append('topicId', topicId);
  return requestFormData<LessonImportOutcomeItem>(
    '/api/admin/lessons/v2/import-revision',
    form,
  );
}

// =========================================================
// Knowledge Library Storage Upload APIs (Private Supabase Bucket)
// =========================================================

export interface StorageUploadConfig {
  enabled: boolean;
  bucket: string;
  maxFileBytes: number;
  allowedExtensions: string[];
  signedUrlTtlSeconds: number;
}

export interface AuthorizeStorageUploadResult {
  uploadId: string;
  signedUploadUrl: string;
  expiresAtUtc: string;
  maxFileBytes: number;
  expectedContentType: string;
}

export function fetchStorageUploadConfig(
  signal?: AbortSignal,
): Promise<StorageUploadConfig> {
  return requestJson<StorageUploadConfig>(
    '/api/admin/lessons/v2/storage-uploads/config',
    { signal },
  );
}

export function authorizeKnowledgeStorageUpload(payload: {
  fileName: string;
  contentType?: string;
  fileSizeBytes: number;
  mode: 'create' | 'update';
  targetTopicId?: string | null;
}): Promise<AuthorizeStorageUploadResult> {
  return requestJson<AuthorizeStorageUploadResult>(
    '/api/admin/lessons/v2/storage-uploads/authorize',
    {
      method: 'POST',
      body: payload,
    },
  );
}

/**
 * Uploads the original document bytes directly to the backend-issued signed Supabase Storage URL.
 * Intentionally does NOT send OVERRIDE cookies or CSRF headers to the external storage host.
 * Does NOT retry automatically on failure.
 */
export async function uploadFileToSignedUrl(
  signedUploadUrl: string,
  file: File,
  contentType: string,
): Promise<void> {
  let parsed: URL;
  try {
    parsed = new URL(signedUploadUrl);
  } catch {
    throw new Error('Server returned an invalid signed upload URL.');
  }
  if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
    throw new Error('Unsupported signed upload URL protocol.');
  }

  const response = await fetch(parsed.toString(), {
    method: 'PUT',
    headers: {
      'Content-Type': contentType,
    },
    body: file,
    credentials: 'omit',
  });

  if (!response.ok) {
    if (response.status === 403 || response.status === 401) {
      throw new Error('Temporary upload URL expired or was rejected by storage (HTTP ' + response.status + ').');
    }
    if (response.status === 413) {
      throw new Error('File exceeds the temporary storage size limit.');
    }
    throw new Error(`Direct storage upload failed (HTTP ${response.status}).`);
  }
}

export function validateKnowledgeStorageUploads(
  uploadIds: string[],
  targetTopicId?: string,
): Promise<{ results: (V2LessonValidationItem & { uploadId?: string })[] }> {
  return requestJson<{ results: (V2LessonValidationItem & { uploadId?: string })[] }>(
    '/api/admin/lessons/v2/storage-uploads/validate',
    {
      method: 'POST',
      body: { uploadIds, targetTopicId: targetTopicId || null },
    },
  );
}

export function importNewTopicsFromStorageV2(
  uploadIds: string[],
  categoryId: string,
  collectionId: string | null,
  confirmDuplicate: boolean,
): Promise<BulkLessonImportResponse> {
  return requestJson<BulkLessonImportResponse>(
    '/api/admin/lessons/v2/storage-uploads/import-new',
    {
      method: 'POST',
      body: {
        uploadIds,
        categoryId,
        collectionId: collectionId || null,
        confirmDuplicate,
      },
    },
  );
}

export async function importTopicRevisionFromStorageV2(
  uploadId: string,
  topicId: string,
): Promise<{ status: number; data: LessonImportOutcomeItem }> {
  const response = await apiFetch('/api/admin/lessons/v2/storage-uploads/import-revision', {
    method: 'POST',
    body: JSON.stringify({ uploadId, topicId }),
  });

  if (response.status >= 500 || response.status === 401 || response.status === 403 || response.status === 410 || response.status === 404) {
    throw new ApiError(response.status, await parseErrorMessage(response));
  }

  const data = (await response.json()) as LessonImportOutcomeItem;
  return { status: response.status, data };
}

export function cancelKnowledgeStorageUpload(uploadId: string): Promise<void> {
  return requestJson<void>(
    `/api/admin/lessons/v2/storage-uploads/${encodeURIComponent(uploadId)}`,
    { method: 'DELETE' },
  );
}

// =========================================================
// Global Search, Enhanced Bookmarks, Lifecycle, Analytics APIs
// =========================================================

export function globalSearch(
  params: {
    q: string;
    categoryId?: string;
    difficulty?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<import('../types').GlobalTopicSearchResponse> {
  return requestJson(
    `/api/search${buildQuery({
      q: params.q,
      categoryId: params.categoryId,
      difficulty: params.difficulty,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 12,
    })}`,
    { signal },
  );
}

export function searchWithinTopic(
  topicId: string,
  params: {
    q: string;
    difficulty?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<import('../types').TopicSearchResponse> {
  return requestJson(
    `/api/search/topics/${encodeURIComponent(topicId)}${buildQuery({
      q: params.q,
      difficulty: params.difficulty,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 10,
    })}`,
    { signal },
  );
}

export function fetchBookmarksFiltered(
  params: {
    q?: string;
    categoryId?: string;
    difficulty?: string;
    type?: string;
    sort?: 'recent' | 'alpha';
  } = {},
  signal?: AbortSignal,
): Promise<import('../types').BookmarkItem[]> {
  return requestJson(
    `/api/learning/bookmarks${buildQuery({
      q: params.q,
      categoryId: params.categoryId,
      difficulty: params.difficulty,
      type: params.type,
      sort: params.sort,
    })}`,
    { signal },
  );
}

export function createBookmarkEntry(payload: {
  topicId: string;
  bookmarkType: 'topic' | 'difficulty' | 'section';
  difficultyLevel?: string | null;
  sectionId?: string | null;
  sectionTitle?: string | null;
  hierarchyPath?: string | null;
  lessonRevision?: number | null;
}): Promise<import('../types').BookmarkItem> {
  return requestJson('/api/learning/bookmarks', {
    method: 'POST',
    body: payload,
  });
}

export function removeBookmarkById(bookmarkId: string): Promise<void> {
  return requestJson<void>(`/api/learning/bookmarks/item/${encodeURIComponent(bookmarkId)}`, {
    method: 'DELETE',
  });
}

export function fetchTopicDependencies(
  topicId: string,
  signal?: AbortSignal,
): Promise<import('../types').ContentDependencySummary> {
  return requestJson(`/api/admin/topics/${encodeURIComponent(topicId)}/dependencies`, { signal });
}

export function fetchLessonDependencies(
  lessonId: string,
  signal?: AbortSignal,
): Promise<import('../types').ContentDependencySummary> {
  return requestJson(`/api/admin/lessons/${encodeURIComponent(lessonId)}/dependencies`, { signal });
}

export function unpublishAdminLesson(
  lessonId: string,
  reason?: string,
): Promise<{ id: string; topicId: string; revision: number; status: string; isActivePublished: boolean }> {
  return requestJson(`/api/admin/lessons/${encodeURIComponent(lessonId)}/unpublish`, {
    method: 'POST',
    body: { reason: reason || null },
  });
}

export function deleteAdminLesson(lessonId: string, reason?: string): Promise<void> {
  return requestJson<void>(
    `/api/admin/lessons/${encodeURIComponent(lessonId)}${buildQuery({ reason })}`,
    { method: 'DELETE' },
  );
}

export function restoreAdminTopic(
  topicId: string,
  reason?: string,
): Promise<{ id: string; isArchived: boolean; isActiveLibrary: boolean }> {
  return requestJson(`/api/admin/topics/${encodeURIComponent(topicId)}/restore`, {
    method: 'POST',
    body: { reason: reason || null },
  });
}

export function deleteAdminTopicPermanent(
  topicId: string,
  confirmTitle: string,
  reason?: string,
): Promise<void> {
  return requestJson<void>(
    `/api/admin/topics/${encodeURIComponent(topicId)}${buildQuery({ confirmTitle, reason })}`,
    { method: 'DELETE' },
  );
}

export function fetchTopicDeleteContentImpact(
  topicId: string,
  signal?: AbortSignal,
): Promise<import('../types').DeleteContentImpact> {
  return requestJson(`/api/admin/topics/${encodeURIComponent(topicId)}/delete-content-impact`, { signal });
}

export function deleteTopicContent(
  topicId: string,
  confirmTitle: string,
  reason: string,
): Promise<{ topicId: string; title: string; isContentDeleted: boolean; deletedRevisions: number; preservedAssessmentAttempts: number }> {
  return requestJson(`/api/admin/topics/${encodeURIComponent(topicId)}/delete-content`, {
    method: 'POST',
    body: { confirmTitle, reason },
  });
}

export function restoreLessonRevision(
  lessonId: string,
  reason?: string,
): Promise<{ id: string; topicId: string; revision: number; restoredFromRevision: number; status: string; title: string }> {
  return requestJson(`/api/admin/lessons/${encodeURIComponent(lessonId)}/restore`, {
    method: 'POST',
    body: { reason: reason || null },
  });
}

export function fetchAdminAuditLogs(
  params: { targetType?: string; action?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<import('../types').AdminAuditLogItem>> {
  return requestJson(
    `/api/admin/audit-logs${buildQuery({
      targetType: params.targetType,
      action: params.action,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 25,
    })}`,
    { signal },
  );
}

export function rebuildSearchIndex(): Promise<{ indexedEntries: number; rebuiltAtUtc: string }> {
  return requestJson('/api/admin/search/reindex', { method: 'POST' });
}

export function sendEngagementHeartbeat(payload: {
  clientSessionId: string;
  sequence: number;
  topicId: string;
  difficultyLevel: string;
  lessonRevision: number;
  sectionId: string;
}): Promise<import('../types').EngagementHeartbeatResponse> {
  return requestJson('/api/learning/engagement/heartbeat', {
    method: 'POST',
    body: payload,
  });
}

export function fetchAdminAnalyticsOverview(
  params: { range?: string; from?: string; to?: string } = {},
  signal?: AbortSignal,
): Promise<import('../types').AdminAnalyticsOverview> {
  return requestJson(
    `/api/admin/analytics/overview${buildQuery({
      range: params.range ?? '30d',
      from: params.from,
      to: params.to,
    })}`,
    { signal },
  );
}

export function fetchAdminAnalyticsLearners(
  params: { q?: string; role?: string; status?: string; sort?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<import('../types').AdminLearnerSummary>> {
  return requestJson(
    `/api/admin/analytics/learners${buildQuery({
      q: params.q,
      role: params.role,
      status: params.status,
      sort: params.sort,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 20,
    })}`,
    { signal },
  );
}

export function fetchAdminAnalyticsLearnerDetail(
  userId: string,
  params: { range?: string; from?: string; to?: string } = {},
  signal?: AbortSignal,
): Promise<import('../types').AdminLearnerDetail> {
  return requestJson(
    `/api/admin/analytics/learners/${encodeURIComponent(userId)}${buildQuery({
      range: params.range ?? '30d',
      from: params.from,
      to: params.to,
    })}`,
    { signal },
  );
}

export function fetchAdminAnalyticsTopics(
  params: { q?: string; sort?: string; range?: string; from?: string; to?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<import('../types').AdminTopicAnalytics>> {
  return requestJson(
    `/api/admin/analytics/topics${buildQuery({
      q: params.q,
      sort: params.sort,
      range: params.range ?? '30d',
      from: params.from,
      to: params.to,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 20,
    })}`,
    { signal },
  );
}

export function fetchAdminAnalyticsTopicRankings(
  params: { range?: string; from?: string; to?: string } = {},
  signal?: AbortSignal,
): Promise<import('../types').AdminTopicRankings> {
  return requestJson(
    `/api/admin/analytics/topics/rankings${buildQuery({
      range: params.range ?? '30d',
      from: params.from,
      to: params.to,
    })}`,
    { signal },
  );
}

export function fetchAdminAnalyticsTopicSections(
  topicId: string,
  params: { range?: string; from?: string; to?: string } = {},
  signal?: AbortSignal,
): Promise<import('../types').SectionEngagementItem[]> {
  return requestJson(
    `/api/admin/analytics/topics/${encodeURIComponent(topicId)}/sections${buildQuery({
      range: params.range ?? '30d',
      from: params.from,
      to: params.to,
    })}`,
    { signal },
  );
}
