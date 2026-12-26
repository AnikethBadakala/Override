import { apiFetch } from '../../lib/api';
import type {
  ReferenceDocumentDetail,
  ReferenceDocumentSummary,
  ReferencePagedResponse,
  ReferenceType,
  ReferenceValidationResult,
} from './referenceTypes';

export class ReferenceApiError extends Error {
  validation?: ReferenceValidationResult;
  constructor(message: string, validation?: ReferenceValidationResult) {
    super(message);
    this.validation = validation;
  }
}

async function apiJson<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await apiFetch(path, init);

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

export function fetchPublishedReferences(
  params: {
    search?: string;
    type?: ReferenceType;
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

export function createReference(payload: {
  title: string;
  referenceType: ReferenceType;
  description?: string;
  externalUrl?: string;
  markdownContent?: string;
  sourceFileName?: string;
}): Promise<{ document: ReferenceDocumentDetail; validation: ReferenceValidationResult | null }> {
  return apiJson('/api/references', {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function updateReference(
  id: string,
  payload: {
    title: string;
    description?: string;
    externalUrl?: string;
    markdownContent?: string;
    sourceFileName?: string;
  },
): Promise<{ document: ReferenceDocumentDetail; validation: ReferenceValidationResult | null }> {
  return apiJson(`/api/references/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });
}

export function deleteReference(id: string): Promise<void> {
  return apiJson(`/api/references/${encodeURIComponent(id)}`, { method: 'DELETE' });
}
