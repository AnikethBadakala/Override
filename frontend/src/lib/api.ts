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
} from '../types';

// In production, default to same-origin relative requests (proxied by Cloudflare Pages Function /api/*).
// In local development, Vite proxies /api/* to http://localhost:5180 (see vite.config.ts).
export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL || '').replace(/\/+$/, '');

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
  try {
    const body = (await response.json()) as {
      title?: string;
      detail?: string;
      errors?: Record<string, string[]>;
    };
    if (body.errors) {
      const firstError = Object.values(body.errors).flat()[0];
      if (firstError) return firstError;
    }
    if (body.detail || body.title) {
      return body.detail || body.title || `Request failed with status ${response.status}.`;
    }
  } catch {
    // Fallback below
  }
  if (response.status === 401) {
    return 'Your session is missing or expired. Please sign in with your Access ID.';
  }
  if (response.status === 403) {
    return 'You do not have permission to perform this action.';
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
  const headers: Record<string, string> = {
    Accept: 'application/json',
  };

  if (method !== 'GET') {
    headers['X-Override-Requested-With'] = '1';
  }

  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(`${API_BASE_URL}${path}`, {
    method,
    headers,
    credentials: 'include',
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
  const response = await fetch(`${API_BASE_URL}${path}`, {
    method: 'POST',
    headers: {
      Accept: 'application/json',
      'X-Override-Requested-With': '1',
    },
    credentials: 'include',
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
