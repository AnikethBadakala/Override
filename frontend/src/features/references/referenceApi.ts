import type {
  ReferenceCategory,
  ReferenceDocumentDetail,
  ReferenceDocumentStatus,
  ReferenceDocumentSummary,
  ReferencePagedResponse,
  ReferenceValidationResult,
} from './referenceTypes';

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

export class ReferenceApiError extends Error {
  validation?: ReferenceValidationResult;
  constructor(message: string, validation?: ReferenceValidationResult) {
    super(message);
    this.validation = validation;
  }
}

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
    let validation: ReferenceValidationResult | undefined;
    try {
      const body = (await res.json()) as {
        title?: string;
        detail?: string;
        validation?: ReferenceValidationResult;
      };
      message = body.title || body.detail || message;
      validation = body.validation;
    } catch {
      // ignore
    }
    throw new ReferenceApiError(message, validation);
  }

  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

function buildQs(params: Record<string, string | number | undefined>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== '') sp.set(k, String(v));
  }
  const q = sp.toString();
  return q ? `?${q}` : '';
}

// Learner APIs
export function fetchReferenceCategories(signal?: AbortSignal): Promise<ReferenceCategory[]> {
  return apiJson('/api/references/categories', { signal });
}

export function fetchReferenceTags(signal?: AbortSignal): Promise<string[]> {
  return apiJson('/api/references/tags', { signal });
}

export function fetchPublishedReferences(
  params: {
    search?: string;
    categoryId?: string;
    tag?: string;
    sortBy?: 'updated_desc' | 'title_asc' | 'title_desc';
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<ReferencePagedResponse<ReferenceDocumentSummary>> {
  return apiJson(`/api/references${buildQs(params)}`, { signal });
}

export function fetchPublishedReferenceDetail(
  id: string,
  signal?: AbortSignal,
): Promise<ReferenceDocumentDetail> {
  return apiJson(`/api/references/${encodeURIComponent(id)}`, { signal });
}

// Admin APIs
export function fetchAdminReferences(
  params: {
    search?: string;
    categoryId?: string;
    status?: string;
    sortBy?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<ReferencePagedResponse<ReferenceDocumentSummary>> {
  return apiJson(`/api/admin/references${buildQs(params)}`, { signal });
}

export function fetchAdminReferenceDetail(
  id: string,
  signal?: AbortSignal,
): Promise<ReferenceDocumentDetail> {
  return apiJson(`/api/admin/references/${encodeURIComponent(id)}`, { signal });
}

export function validateAdminReferenceMarkdown(
  fileName: string | undefined,
  content: string,
): Promise<ReferenceValidationResult> {
  return apiJson('/api/admin/references/validate', {
    method: 'POST',
    body: JSON.stringify({ fileName, content }),
  });
}

export function createAdminReference(payload: {
  title: string;
  categoryId: string;
  description?: string;
  tags: string[];
  markdownContent: string;
  sourceFileName?: string;
  publishImmediately: boolean;
}): Promise<{ document: ReferenceDocumentDetail; validation: ReferenceValidationResult }> {
  return apiJson('/api/admin/references', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function updateAdminReference(
  id: string,
  payload: {
    title: string;
    categoryId: string;
    description?: string;
    tags: string[];
    markdownContent?: string;
    sourceFileName?: string;
  },
): Promise<{ document: ReferenceDocumentDetail; validation: ReferenceValidationResult | null }> {
  return apiJson(`/api/admin/references/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });
}

export function setAdminReferenceStatus(
  id: string,
  status: ReferenceDocumentStatus,
): Promise<{ status: ReferenceDocumentStatus }> {
  return apiJson(`/api/admin/references/${encodeURIComponent(id)}/status`, {
    method: 'PATCH',
    body: JSON.stringify({ status }),
  });
}

export function deleteAdminReference(id: string): Promise<void> {
  return apiJson(`/api/admin/references/${encodeURIComponent(id)}`, { method: 'DELETE' });
}

export function fetchAdminReferenceCategories(signal?: AbortSignal): Promise<ReferenceCategory[]> {
  return apiJson('/api/admin/references/categories', { signal });
}

export function createAdminReferenceCategory(payload: {
  name: string;
  description?: string;
  displayOrder: number;
}): Promise<ReferenceCategory> {
  return apiJson('/api/admin/references/categories', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function updateAdminReferenceCategory(
  id: string,
  payload: { name: string; description?: string; displayOrder: number },
): Promise<ReferenceCategory> {
  return apiJson(`/api/admin/references/categories/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });
}

export function deleteAdminReferenceCategory(id: string): Promise<void> {
  return apiJson(`/api/admin/references/categories/${encodeURIComponent(id)}`, {
    method: 'DELETE',
  });
}
