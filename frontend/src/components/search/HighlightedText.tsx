import { useMemo, type ReactNode } from 'react';

function escapeRegex(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

export function buildHighlightTokens(query: string): string[] {
  const trimmed = query.trim();
  if (trimmed.length < 2) return [];
  const parts = trimmed
    .split(/[\s,;()[\]"']+/)
    .map((t) => t.trim())
    .filter((t) => t.length >= 2)
    .slice(0, 8);
  if (parts.length === 0) return [trimmed];
  return Array.from(new Set(parts)).sort((a, b) => b.length - a.length);
}

/**
 * Safely renders text with matching search terms wrapped in React <mark> elements.
 * Never uses dangerouslySetInnerHTML or executable HTML.
 */
export function highlightPlainText(text: string, tokens: string[]): ReactNode {
  if (!text || tokens.length === 0) return text;

  const pattern = new RegExp(`(${tokens.map(escapeRegex).join('|')})`, 'gi');
  const segments = text.split(pattern);
  if (segments.length <= 1) return text;

  const lowerTokens = new Set(tokens.map((t) => t.toLowerCase()));

  return (
    <>
      {segments.map((seg, idx) =>
        lowerTokens.has(seg.toLowerCase()) ? (
          <mark key={idx} className="search-highlight">
            {seg}
          </mark>
        ) : (
          seg
        ),
      )}
    </>
  );
}

export function HighlightedText({ text, query }: { text: string; query: string }): ReactNode {
  const tokens = useMemo(() => buildHighlightTokens(query), [query]);
  return highlightPlainText(text, tokens);
}
