const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

async function apiJson<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  const method = (init.method ?? 'GET').toUpperCase();
  if (method !== 'GET' && method !== 'HEAD') {
    headers.set('X-Override-CSRF', '1');
  }
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }
  const res = await fetch(`${API_BASE}${path}`, {
    credentials: 'include',
    ...init,
    headers,
  });
  if (!res.ok) {
    let message = `Request failed (${res.status})`;
    try {
      const body = (await res.json()) as { title?: string; message?: string; detail?: string };
      message = body.title || body.message || body.detail || message;
    } catch {
      // ignore
    }
    throw new Error(message);
  }
  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

export interface UserDataImpactCounts {
  topicProgress: number;
  sectionProgress: number;
  lessonAssessmentAttempts: number;
  revisionSchedules: number;
  bookmarks: number;
  projectBookmarks: number;
  personalNotes: number;
  topicSuggestions: number;
  userActivity: number;
  xpTransactions: number;
  engagementDaily: number;
  heartbeatStates: number;
  roadmapEnrollments: number;
  projectEnrollments: number;
  projectTaskProgress: number;
  independentAssessments: number;
  independentAssessmentAttempts: number;
  activeSessions: number;
  totalRecords: number;
}

export interface SharedReferenceCounts {
  publishedLessons: number;
  publishedProjectRevisions: number;
  uploadedProjectPackages: number;
  importHistoryRecords: number;
  reviewedSuggestions: number;
  auditLogsAuthored: number;
}

export interface UserDataImpactPreview {
  userId: string;
  displayName: string;
  role: string;
  isActive: boolean;
  operation: 'reset_learning_data' | 'permanent_delete_user';
  canProceed: boolean;
  blockReason?: string | null;
  willDelete: UserDataImpactCounts;
  sharedReferencesPreserved: SharedReferenceCounts;
  preservedItems: string[];
  deletedCategories: string[];
}

export interface DestructiveUserActionResult {
  succeeded: boolean;
  operation: string;
  targetUserId: string;
  deletedCounts: UserDataImpactCounts;
  detachedSharedReferences: SharedReferenceCounts;
  revokedSessions: number;
  executedAtUtc: string;
}

export interface AdminAssessmentSummaryItem {
  userId: string;
  displayName: string;
  subjectName: string;
  category: string;
  attemptCount: number;
  latestScorePercent: number | null;
  bestScorePercent: number | null;
  scoringMethod: string;
  lastAssessmentAtUtc: string;
}

export function previewResetLearningData(
  userId: string,
  signal?: AbortSignal,
): Promise<UserDataImpactPreview> {
  return apiJson(`/api/admin/users/${encodeURIComponent(userId)}/reset-preview`, { signal });
}

export function executeResetLearningData(
  userId: string,
  confirmDisplayName: string,
  reason: string,
): Promise<DestructiveUserActionResult> {
  return apiJson(`/api/admin/users/${encodeURIComponent(userId)}/reset-learning-data`, {
    method: 'POST',
    body: JSON.stringify({ confirmDisplayName, reason }),
  });
}

export function previewDeleteUser(
  userId: string,
  signal?: AbortSignal,
): Promise<UserDataImpactPreview> {
  return apiJson(`/api/admin/users/${encodeURIComponent(userId)}/delete-preview`, { signal });
}

export function executeDeleteUser(
  userId: string,
  confirmDisplayName: string,
  reason: string,
): Promise<DestructiveUserActionResult> {
  return apiJson(`/api/admin/users/${encodeURIComponent(userId)}/delete`, {
    method: 'POST',
    body: JSON.stringify({ confirmDisplayName, reason }),
  });
}

export function fetchAdminAssessmentSummaries(
  userId?: string,
  signal?: AbortSignal,
): Promise<AdminAssessmentSummaryItem[]> {
  const qs = userId ? `?userId=${encodeURIComponent(userId)}` : '';
  return apiJson(`/api/admin/assessments/summary${qs}`, { signal });
}
