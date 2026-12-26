import type {
  AssessmentCategory,
  AssessmentPreviewResponse,
  AssessmentValidationIssue,
  AttemptResultResponse,
  AttemptWorkspaceResponse,
  IndependentAssessmentSummary,
  LearnerAnswer,
  PersonalAssessmentAnalytics,
  ScenarioSelfEvalRating,
  SubjectHistoryGroup,
} from './assessmentTypes';

const API_BASE = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

export class AssessmentApiError extends Error {
  errors: AssessmentValidationIssue[];
  constructor(message: string, errors: AssessmentValidationIssue[] = []) {
    super(message);
    this.errors = errors;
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
    let errors: AssessmentValidationIssue[] = [];
    try {
      const body = (await res.json()) as {
        title?: string;
        message?: string;
        detail?: string;
        errors?: AssessmentValidationIssue[];
      };
      message = body.title || body.message || body.detail || message;
      if (Array.isArray(body.errors)) errors = body.errors;
    } catch {
      // ignore
    }
    throw new AssessmentApiError(message, errors);
  }
  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

function buildQs(params: Record<string, string | undefined>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v && v.trim().length > 0) sp.set(k, v.trim());
  }
  const s = sp.toString();
  return s ? `?${s}` : '';
}

export function validateAssessmentJson(
  subjectName: string,
  category: AssessmentCategory,
  rawJson: string,
): Promise<AssessmentPreviewResponse> {
  return apiJson('/api/assessments/validate', {
    method: 'POST',
    body: JSON.stringify({ subjectName, category, rawJson }),
  });
}

export function uploadAssessmentJson(
  subjectName: string,
  category: AssessmentCategory,
  rawJson: string,
): Promise<IndependentAssessmentSummary> {
  return apiJson('/api/assessments/upload', {
    method: 'POST',
    body: JSON.stringify({ subjectName, category, rawJson }),
  });
}

export function fetchAssessments(
  params: { category?: string; search?: string } = {},
  signal?: AbortSignal,
): Promise<IndependentAssessmentSummary[]> {
  return apiJson(`/api/assessments${buildQs(params)}`, { signal });
}

export function removeAssessment(id: string): Promise<void> {
  return apiJson(`/api/assessments/${encodeURIComponent(id)}`, { method: 'DELETE' });
}

export function startAssessmentAttempt(assessmentId: string): Promise<AttemptWorkspaceResponse> {
  return apiJson(`/api/assessments/${encodeURIComponent(assessmentId)}/attempts`, {
    method: 'POST',
  });
}

export function fetchAttemptWorkspace(
  attemptId: string,
  signal?: AbortSignal,
): Promise<AttemptWorkspaceResponse> {
  return apiJson(`/api/assessments/attempts/${encodeURIComponent(attemptId)}`, { signal });
}

export function saveAttemptProgress(
  attemptId: string,
  payload: {
    currentQuestionIndex: number;
    elapsedSeconds: number;
    expectedConcurrencyVersion: number;
    answers: Record<string, LearnerAnswer>;
    flaggedQuestionIds: string[];
  },
): Promise<{ concurrencyVersion: number; answeredCount: number; lastSavedAtUtc: string }> {
  return apiJson(`/api/assessments/attempts/${encodeURIComponent(attemptId)}`, {
    method: 'PUT',
    body: JSON.stringify(payload),
  });
}

export function submitAttempt(
  attemptId: string,
  payload: {
    elapsedSeconds: number;
    expectedConcurrencyVersion: number;
    answers: Record<string, LearnerAnswer>;
    flaggedQuestionIds: string[];
  },
): Promise<AttemptResultResponse> {
  return apiJson(`/api/assessments/attempts/${encodeURIComponent(attemptId)}/submit`, {
    method: 'POST',
    body: JSON.stringify(payload),
  });
}

export function submitSelfEvaluation(
  attemptId: string,
  ratings: Record<string, ScenarioSelfEvalRating>,
): Promise<AttemptResultResponse> {
  return apiJson(`/api/assessments/attempts/${encodeURIComponent(attemptId)}/self-evaluate`, {
    method: 'POST',
    body: JSON.stringify({ ratings }),
  });
}

export function fetchAttemptResult(
  attemptId: string,
  signal?: AbortSignal,
): Promise<AttemptResultResponse> {
  return apiJson(`/api/assessments/attempts/${encodeURIComponent(attemptId)}/result`, { signal });
}

export function fetchAssessmentHistoryGrouped(
  params: { search?: string; category?: string; difficulty?: string; sortBy?: string } = {},
  signal?: AbortSignal,
): Promise<SubjectHistoryGroup[]> {
  return apiJson(`/api/assessments/history${buildQs(params)}`, { signal });
}

export function fetchPersonalAssessmentAnalytics(
  signal?: AbortSignal,
): Promise<PersonalAssessmentAnalytics> {
  return apiJson('/api/assessments/analytics', { signal });
}
