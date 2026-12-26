import { API_BASE_URL, apiFetch } from '../../lib/api';
import type { PagedResponse } from '../../types';
import type {
  AdminProjectConversionPromptDetail,
  AdminProjectRevisionItem,
  AdminProjectSummary,
  ProjectAnalyticsResponse,
  ProjectBookmarkItem,
  ProjectCardItem,
  ProjectCategoryItem,
  ProjectDetailResponse,
  ProjectDocument,
  ProjectLanguage,
  PublishedProjectConversionPrompt,
  UserProjectHistoryItem,
} from './projectTypes';
import type { PromptValidationResult } from '../assessments/promptTypes';

async function apiJson<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await apiFetch(path, init);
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
  return `${API_BASE_URL}/api/projects/${encodeURIComponent(projectId)}/packages/${encodeURIComponent(packageId)}/download`;
}

export function getSourceMarkdownDownloadUrl(revisionId: string): string {
  return `${API_BASE_URL}/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/source-markdown`;
}

// --- Project Conversion Prompt ---
export function fetchPublishedProjectConversionPrompt(
  signal?: AbortSignal,
): Promise<PublishedProjectConversionPrompt> {
  return apiJson('/api/project-conversion-prompt', { signal });
}

export function fetchAdminProjectConversionPrompt(
  signal?: AbortSignal,
): Promise<AdminProjectConversionPromptDetail> {
  return apiJson('/api/admin/project-conversion-prompt', { signal });
}

export function validateAdminProjectConversionPrompt(
  templateContent: string,
): Promise<PromptValidationResult> {
  return apiJson('/api/admin/project-conversion-prompt/validate', {
    method: 'POST',
    body: JSON.stringify({ templateContent }),
  });
}

export function saveAdminProjectConversionPromptDraft(payload: {
  name?: string;
  description?: string;
  templateContent: string;
  changeSummary?: string;
}): Promise<{ revision: AdminProjectConversionPromptDetail['revisions'][number]; validation: PromptValidationResult }> {
  return apiJson('/api/admin/project-conversion-prompt/drafts', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function publishAdminProjectConversionPromptRevision(
  revisionId: string,
): Promise<{ published: boolean; validation: PromptValidationResult }> {
  return apiJson(`/api/admin/project-conversion-prompt/revisions/${encodeURIComponent(revisionId)}/publish`, {
    method: 'POST',
  });
}

export function restoreAdminProjectConversionPromptRevision(
  revisionId: string,
): Promise<{ restored: boolean; validation: PromptValidationResult }> {
  return apiJson(`/api/admin/project-conversion-prompt/revisions/${encodeURIComponent(revisionId)}/restore`, {
    method: 'POST',
  });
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

export function validateProjectUpload(projectFile: File, targetProjectId?: string): Promise<{
  valid: boolean;
  sourceFormat?: 'markdown' | 'json';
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
  fd.append('projectFile', projectFile);
  if (targetProjectId) fd.append('targetProjectId', targetProjectId);
  return apiJson('/api/admin/projects/validate', { method: 'POST', body: fd });
}

export function importNewProject(payload: {
  categoryId: string;
  projectFile: File;
  dotnetZip?: File | null;
  pythonZip?: File | null;
  resources?: File[];
  confirmDuplicate: boolean;
}): Promise<{ status: string; projectId: string | null; revisionId: string | null; revision: number | null; title: string | null; sourceFormat?: string; errors: string[]; warnings: string[]; message: string }> {
  const fd = new FormData();
  fd.append('categoryId', payload.categoryId);
  fd.append('confirmDuplicate', payload.confirmDuplicate ? 'true' : 'false');
  fd.append('projectFile', payload.projectFile);
  if (payload.dotnetZip) fd.append('dotnetZip', payload.dotnetZip);
  if (payload.pythonZip) fd.append('pythonZip', payload.pythonZip);
  for (const rf of payload.resources ?? []) fd.append('resources', rf);
  return apiJson('/api/admin/projects/import-new', { method: 'POST', body: fd });
}

export function importProjectRevision(
  projectId: string,
  payload: { projectFile: File; dotnetZip?: File | null; pythonZip?: File | null; resources?: File[] },
): Promise<{ status: string; projectId: string | null; revisionId: string | null; revision: number | null; title: string | null; sourceFormat?: string; errors: string[]; warnings: string[]; message: string }> {
  const fd = new FormData();
  fd.append('projectFile', payload.projectFile);
  if (payload.dotnetZip) fd.append('dotnetZip', payload.dotnetZip);
  if (payload.pythonZip) fd.append('pythonZip', payload.pythonZip);
  for (const rf of payload.resources ?? []) fd.append('resources', rf);
  return apiJson(`/api/admin/projects/${encodeURIComponent(projectId)}/import-revision`, { method: 'POST', body: fd });
}

export function uploadProjectPackage(revisionId: string, file: File, packageKind: 'source' | 'resource', language?: ProjectLanguage, resourceKey?: string): Promise<{ message: string }> {
  const fd = new FormData();
  fd.append('file', file);
  fd.append('packageKind', packageKind);
  if (language) fd.append('language', language);
  if (resourceKey) fd.append('resourceKey', resourceKey);
  return apiJson(`/api/admin/projects/revisions/${encodeURIComponent(revisionId)}/packages`, { method: 'POST', body: fd });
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
