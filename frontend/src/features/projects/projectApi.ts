import type { PagedResponse } from '../../types';
import type {
  AdminProjectRevisionItem,
  AdminProjectSummary,
  ProjectAnalyticsResponse,
  ProjectBookmarkItem,
  ProjectCardItem,
  ProjectCategoryItem,
  ProjectDetailResponse,
  ProjectDocument,
  ProjectLanguage,
  UserProjectHistoryItem,
} from './projectTypes';

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');
const CSRF_HEADERS = { 'X-Override-CSRF': '1' };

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

function buildQs(params: Record<string, string | number | boolean | undefined | null>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && String(v).length > 0) {
      sp.set(k, String(v));
    }
  }
  const s = sp.toString();
  return s ? `?${s}` : '';
}

export function fetchProjectCategories(signal?: AbortSignal): Promise<ProjectCategoryItem[]> {
  return apiJson('/api/projects/categories', { signal });
}

export function fetchPublishedProjects(
  params: { q?: string; categoryId?: string; difficulty?: string; page?: number; pageSize?: number } = {},
  signal?: AbortSignal,
): Promise<PagedResponse<ProjectCardItem>> {
  return apiJson(`/api/projects${buildQs(params)}`, { signal });
}

export function fetchProjectDetail(projectId: string, signal?: AbortSignal): Promise<ProjectDetailResponse> {
  return apiJson(`/api/projects/${encodeURIComponent(projectId)}`, { signal });
}

export function selectProjectLanguage(
  projectId: string,
  language: ProjectLanguage,
  confirmSwitch?: boolean,
): Promise<{ projectId: string; selectedLanguage: ProjectLanguage; currentRevision: number }> {
  return apiJson(`/api/projects/${encodeURIComponent(projectId)}/select-language`, {
    method: 'POST',
    body: JSON.stringify({ language, confirmSwitch }),
  });
}

export function toggleProjectTask(
  projectId: string,
  taskId: string,
  language: ProjectLanguage,
  isCompleted: boolean,
): Promise<{ isCompleted: boolean; completedRequiredTasks: number; totalRequiredTasks: number; progressPercent: number }> {
  return apiJson(`/api/projects/${encodeURIComponent(projectId)}/tasks/${encodeURIComponent(taskId)}`, {
    method: 'PUT',
    body: JSON.stringify({ language, isCompleted }),
  });
}

export function fetchMyProjectHistory(signal?: AbortSignal): Promise<UserProjectHistoryItem[]> {
  return apiJson('/api/projects/my-history', { signal });
}

export function fetchProjectBookmarks(signal?: AbortSignal): Promise<ProjectBookmarkItem[]> {
  return apiJson('/api/projects/bookmarks', { signal });
}

export function addProjectBookmark(projectId: string): Promise<{ id: string; projectId: string; bookmarked: boolean }> {
  return apiJson(`/api/projects/${encodeURIComponent(projectId)}/bookmark`, { method: 'POST' });
}

export function removeProjectBookmark(projectId: string): Promise<void> {
  return apiJson(`/api/projects/${encodeURIComponent(projectId)}/bookmark`, { method: 'DELETE' });
}

export function getPackageDownloadUrl(projectId: string, packageId: string): string {
  return `${API_BASE}/api/projects/${encodeURIComponent(projectId)}/packages/${encodeURIComponent(packageId)}/download`;
}

// --- Admin ---
export function fetchAdminProjectCategories(includeArchived = false): Promise<ProjectCategoryItem[]> {
  return apiJson(`/api/admin/project-categories${buildQs({ includeArchived })}`);
}

export function createAdminProjectCategory(payload: { name: string; description?: string | null; displayOrder?: number }): Promise<ProjectCategoryItem> {
  return apiJson('/api/admin/project-categories', { method: 'POST', body: JSON.stringify(payload) });
}

export function updateAdminProjectCategory(id: string, payload: { name: string; description?: string | null; displayOrder?: number }): Promise<ProjectCategoryItem> {
  return apiJson(`/api/admin/project-categories/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify(payload) });
}

export function archiveAdminProjectCategory(id: string, isArchived: boolean): Promise<{ id: string; isArchived: boolean }> {
  return apiJson(`/api/admin/project-categories/${encodeURIComponent(id)}/archive`, {
    method: 'PATCH',
    body: JSON.stringify({ isArchived }),
  });
}

export function fetchAdminProjects(params: { search?: string; categoryId?: string; status?: string } = {}): Promise<AdminProjectSummary[]> {
  return apiJson(`/api/admin/projects${buildQs(params)}`);
}

export function fetchAdminProjectRevisions(projectId: string): Promise<AdminProjectRevisionItem[]> {
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/revisions`);
}

export function fetchAdminProjectRevisionDetail(revisionId: string): Promise<{ id: string; projectId: string; revision: number; title: string; status: string; document: ProjectDocument }> {
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}`);
}

export function validateProjectUpload(projectJson: File, targetProjectId?: string): Promise<{
  valid: boolean;
  errors: string[];
  warnings: string[];
  duplicateWarnings: Array<{ projectId: string; title: string; categoryId: string }>;
  summary: {
    title: string;
    shortDescription: string;
    suggestedCategory: string | null;
    difficulty: string;
    estimatedHours: number;
    hasZeroCostPath: boolean;
    prerequisiteGroupCount: number;
    milestoneCount: number;
    taskCount: number;
  } | null;
}> {
  const fd = new FormData();
  fd.append('projectJson', projectJson);
  if (targetProjectId) fd.append('targetProjectId', targetProjectId);
  return apiJson('/api/admin/projects/validate', { method: 'POST', body: fd, headers: CSRF_HEADERS });
}

export function importNewProject(payload: {
  categoryId: string;
  projectJson: File;
  dotnetZip?: File | null;
  pythonZip?: File | null;
  confirmDuplicate: boolean;
}): Promise<{ status: string; projectId: string | null; revisionId: string | null; revision: number | null; title: string | null; errors: string[]; warnings: string[]; message: string }> {
  const fd = new FormData();
  fd.append('categoryId', payload.categoryId);
  fd.append('confirmDuplicate', payload.confirmDuplicate ? 'true' : 'false');
  fd.append('projectJson', payload.projectJson);
  if (payload.dotnetZip) fd.append('dotnetZip', payload.dotnetZip);
  if (payload.pythonZip) fd.append('pythonZip', payload.pythonZip);
  return apiJson('/api/admin/projects/import-new', { method: 'POST', body: fd, headers: CSRF_HEADERS });
}

export function importProjectRevision(
  projectId: string,
  payload: { projectJson: File; dotnetZip?: File | null; pythonZip?: File | null },
): Promise<{ status: string; projectId: string | null; revisionId: string | null; revision: number | null; title: string | null; errors: string[]; warnings: string[]; message: string }> {
  const fd = new FormData();
  fd.append('projectJson', payload.projectJson);
  if (payload.dotnetZip) fd.append('dotnetZip', payload.dotnetZip);
  if (payload.pythonZip) fd.append('pythonZip', payload.pythonZip);
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/import-revision`, { method: 'POST', body: fd, headers: CSRF_HEADERS });
}

export function uploadProjectPackage(revisionId: string, file: File, packageKind: 'source' | 'resource', language?: ProjectLanguage, resourceKey?: string): Promise<{ message: string }> {
  const fd = new FormData();
  fd.append('file', file);
  fd.append('packageKind', packageKind);
  if (language) fd.append('language', language);
  if (resourceKey) fd.append('resourceKey', resourceKey);
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/packages`, { method: 'POST', body: fd, headers: CSRF_HEADERS });
}

export function publishProjectRevision(revisionId: string): Promise<{ id: string; revision: number; status: string }> {
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/publish`, { method: 'POST' });
}

export function unpublishProjectRevision(revisionId: string, reason?: string): Promise<{ id: string; revision: number; status: string }> {
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/unpublish`, {
    method: 'POST',
    body: JSON.stringify({ reason: reason || null }),
  });
}

export function restoreProjectRevision(revisionId: string): Promise<{ id: string; revision: number; status: string }> {
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/restore`, { method: 'POST' });
}

export function archiveAdminProject(projectId: string, isArchived: boolean): Promise<{ id: string; isArchived: boolean }> {
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/archive`, {
    method: 'PATCH',
    body: JSON.stringify({ isArchived }),
  });
}

export function fetchProjectDeleteImpact(projectId: string): Promise<{
  projectId: string;
  title: string;
  affectedLearners: number;
  willRemove: string[];
  willPreserve: string[];
}> {
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/delete-content-impact`);
}

export function deleteProjectContent(projectId: string, confirmTitle: string, reason: string): Promise<{ deletedRevisions: number; deletedPackages: number }> {
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/delete-content`, {
    method: 'POST',
    body: JSON.stringify({ confirmTitle, reason }),
  });
}

export function fetchProjectAnalytics(params: { projectId?: string; userId?: string } = {}): Promise<ProjectAnalyticsResponse> {
  return apiJson(`/api/admin/analytics/projects${buildQs(params)}`);
}
