let activeUserScope = 'anonymous';

export function setStorageUserScope(userId: string | null): void {
  activeUserScope = userId && userId.trim().length > 0 ? userId.trim() : 'anonymous';
}

function scopedKey(base: string): string {
  return `${base}:${activeUserScope}`;
}

const BOOKMARKS_KEY = 'override-bookmarks';
const NOTES_PREFIX = 'override-note-';
const COMPLETED_SECTIONS_PREFIX = 'override-completed-sections-';

export function loadBookmarks(): string[] {
  try {
    const raw = window.localStorage.getItem(scopedKey(BOOKMARKS_KEY));
    if (!raw) return ['OVR-4825AC2CCDC0A06E'];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed.filter((x): x is string => typeof x === 'string') : [];
  } catch {
    return ['OVR-4825AC2CCDC0A06E'];
  }
}

export function saveBookmarks(ids: string[]): void {
  window.localStorage.setItem(scopedKey(BOOKMARKS_KEY), JSON.stringify(ids));
}

export function loadNote(topicId: string): string {
  return window.localStorage.getItem(scopedKey(`${NOTES_PREFIX}${topicId}`)) ?? '';
}

export function saveNote(topicId: string, content: string): void {
  window.localStorage.setItem(scopedKey(`${NOTES_PREFIX}${topicId}`), content);
}

export function loadCompletedSections(topicId: string, level: string): string[] {
  try {
    const raw = window.localStorage.getItem(
      scopedKey(`${COMPLETED_SECTIONS_PREFIX}${topicId}-${level}`),
    );
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed.filter((x): x is string => typeof x === 'string') : [];
  } catch {
    return [];
  }
}

export function saveCompletedSections(topicId: string, level: string, ids: string[]): void {
  window.localStorage.setItem(
    scopedKey(`${COMPLETED_SECTIONS_PREFIX}${topicId}-${level}`),
    JSON.stringify(ids),
  );
}
