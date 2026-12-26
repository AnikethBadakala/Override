import { apiFetch } from '../../lib/api';
import type { AssessmentCategory } from './assessmentTypes';
import type {
  AdminPromptRevision,
  AdminPromptTemplateDetail,
  AdminPromptTemplateSummary,
  PromptPreviewResponse,
  PromptPreviewSampleInput,
  PromptValidationResult,
  PublishedPromptDetail,
  PublishedPromptSummary,
} from './promptTypes';

export class PromptApiError extends Error {
  validation?: PromptValidationResult;
  constructor(message: string, validation?: PromptValidationResult) {
    super(message);
    this.validation = validation;
  }
}

async function apiJson<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await apiFetch(path, init);

  if (!res.ok) {
    let message = `Request failed (${res.status})`;
    let validation: PromptValidationResult | undefined;
    try {
      const body = (await res.json()) as {
        title?: string;
        detail?: string;
        validation?: PromptValidationResult;
      };
      message = body.title || body.detail || message;
      validation = body.validation;
    } catch {
      // ignore parse failure
    }
    throw new PromptApiError(message, validation);
  }

  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

export function fetchPublishedPrompts(signal?: AbortSignal): Promise<PublishedPromptSummary[]> {
  return apiJson('/api/assessment-prompts', { signal });
}

export function fetchPublishedPrompt(
  category: AssessmentCategory,
  signal?: AbortSignal,
): Promise<PublishedPromptDetail> {
  return apiJson(`/api/assessment-prompts/${encodeURIComponent(category)}`, { signal });
}

export function fetchAdminPrompts(signal?: AbortSignal): Promise<AdminPromptTemplateSummary[]> {
  return apiJson('/api/admin/assessment-prompts', { signal });
}

export function fetchAdminPromptDetail(
  category: AssessmentCategory,
  signal?: AbortSignal,
): Promise<AdminPromptTemplateDetail> {
  return apiJson(`/api/admin/assessment-prompts/${encodeURIComponent(category)}`, { signal });
}

export function validateAdminPrompt(
  category: AssessmentCategory,
  templateContent: string,
): Promise<PromptValidationResult> {
  return apiJson(`/api/admin/assessment-prompts/${encodeURIComponent(category)}/validate`, {
    method: 'POST',
    body: JSON.stringify({ templateContent }),
  });
}

export function previewAdminPrompt(
  category: AssessmentCategory,
  templateContent: string,
  sampleValues?: PromptPreviewSampleInput,
): Promise<PromptPreviewResponse> {
  return apiJson(`/api/admin/assessment-prompts/${encodeURIComponent(category)}/preview`, {
    method: 'POST',
    body: JSON.stringify({ templateContent, sampleValues }),
  });
}

export function saveAdminPromptDraft(
  category: AssessmentCategory,
  payload: {
    name?: string;
    description?: string;
    templateContent: string;
    changeSummary?: string;
  },
): Promise<{ revision: AdminPromptRevision; validation: PromptValidationResult }> {
  return apiJson(`/api/admin/assessment-prompts/${encodeURIComponent(category)}/drafts`, {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function publishAdminPromptRevision(
  category: AssessmentCategory,
  revisionId: string,
): Promise<{ published: boolean; validation: PromptValidationResult }> {
  return apiJson(
    `/api/admin/assessment-prompts/${encodeURIComponent(category)}/revisions/${encodeURIComponent(revisionId)}/publish`,
    { method: 'POST' },
  );
}

export function restoreAdminPromptRevision(
  category: AssessmentCategory,
  revisionId: string,
): Promise<{ restored: boolean; validation: PromptValidationResult }> {
  return apiJson(
    `/api/admin/assessment-prompts/${encodeURIComponent(category)}/revisions/${encodeURIComponent(revisionId)}/restore`,
    { method: 'POST' },
  );
}

export function setAdminPromptStatus(
  category: AssessmentCategory,
  isActive: boolean,
): Promise<{ isActive: boolean }> {
  return apiJson(`/api/admin/assessment-prompts/${encodeURIComponent(category)}/status`, {
    method: 'PATCH',
    body: JSON.stringify({ isActive }),
  });
}
