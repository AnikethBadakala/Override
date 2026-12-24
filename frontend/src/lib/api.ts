import type {
  AdminUserSummary,
  AppRole,
  CurrentUser,
  HealthResponse,
  ReadinessResponse,
  ReplaceAccessIdResponse,
  UpdateProfileInput,
  UserProfile,
} from '../types';

const DEFAULT_API_BASE_URL = 'http://localhost:5180';

export const API_BASE_URL = (
  import.meta.env.VITE_API_BASE_URL || DEFAULT_API_BASE_URL
).replace(/\/+$/, '');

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
