import type { LessonHierarchyNode, LessonLevel, LessonSection } from '../types';

export interface FlattenedSectionEntry {
  section: LessonSection;
  ancestorIds: string[];
  ancestorTitles: string[];
  hierarchyPath: string | null;
}

export interface NodeProgressMetrics {
  completed: number;
  total: number;
  percent: number;
}

export const HIERARCHY_SEPARATOR = ' → ';

export function hasHierarchy(level: LessonLevel | null | undefined): boolean {
  return Boolean(level?.chapters && level.chapters.length > 0);
}

/**
 * Flattens all learning sections for a difficulty level in recommended learning order:
 * direct level sections first (focused/hybrid intro), then depth-first traversal of chapters and subtopics.
 */
export function flattenLevelSections(level: LessonLevel | null | undefined): FlattenedSectionEntry[] {
  if (!level) return [];
  const result: FlattenedSectionEntry[] = [];

  for (const section of level.sections ?? []) {
    result.push({
      section,
      ancestorIds: [],
      ancestorTitles: [],
      hierarchyPath: null,
    });
  }

  for (const chapter of level.chapters ?? []) {
    traverseNode(chapter, [], [], result);
  }

  return result;
}

function traverseNode(
  node: LessonHierarchyNode,
  parentIds: string[],
  parentTitles: string[],
  output: FlattenedSectionEntry[],
): void {
  const currentIds = [...parentIds, node.id];
  const currentTitles = [...parentTitles, node.title];
  const hierarchyPath = currentTitles.join(HIERARCHY_SEPARATOR);

  for (const section of node.sections ?? []) {
    output.push({
      section,
      ancestorIds: currentIds,
      ancestorTitles: currentTitles,
      hierarchyPath,
    });
  }

  for (const subtopic of node.subtopics ?? []) {
    traverseNode(subtopic, currentIds, currentTitles, output);
  }
}

export function collectAllNodeIds(chapters: LessonHierarchyNode[] | undefined): string[] {
  if (!chapters || chapters.length === 0) return [];
  const ids: string[] = [];
  const visit = (node: LessonHierarchyNode) => {
    ids.push(node.id);
    for (const sub of node.subtopics ?? []) {
      visit(sub);
    }
  };
  for (const ch of chapters) visit(ch);
  return ids;
}

export function getAncestorIdsForSection(
  level: LessonLevel | null | undefined,
  sectionId: string,
): string[] {
  const found = flattenLevelSections(level).find((entry) => entry.section.id === sectionId);
  return found?.ancestorIds ?? [];
}

/**
 * Computes progress for a chapter or subtopic node using strictly unique descendant leaf sections
 * (never double-counting parent and child completion).
 */
export function computeNodeProgress(
  node: LessonHierarchyNode,
  completedIds: Set<string>,
): NodeProgressMetrics {
  const leafIds = new Set<string>();
  const gather = (n: LessonHierarchyNode) => {
    for (const sec of n.sections ?? []) {
      leafIds.add(sec.id);
    }
    for (const sub of n.subtopics ?? []) {
      gather(sub);
    }
  };
  gather(node);

  const total = leafIds.size;
  let completed = 0;
  for (const id of leafIds) {
    if (completedIds.has(id)) completed += 1;
  }
  const percent = total > 0 ? Math.round((completed / total) * 100) : 0;
  return { completed, total, percent };
}

export function countHierarchyStats(level: LessonLevel | null | undefined): {
  chapters: number;
  subtopics: number;
  sections: number;
} {
  if (!level) return { chapters: 0, subtopics: 0, sections: 0 };
  const chapters = level.chapters?.length ?? 0;
  let subtopics = 0;
  const walkSubs = (node: LessonHierarchyNode) => {
    for (const sub of node.subtopics ?? []) {
      subtopics += 1;
      walkSubs(sub);
    }
  };
  for (const ch of level.chapters ?? []) walkSubs(ch);
  const sections = flattenLevelSections(level).length;
  return { chapters, subtopics, sections };
}
