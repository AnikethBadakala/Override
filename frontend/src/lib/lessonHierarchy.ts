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

export interface ConceptGroup {
  id: string;
  title: string;
  description?: string | null;
  sections: LessonSection[];
  ancestorIds: string[];
  ancestorTitles: string[];
  chapterId: string | null;
  chapterTitle: string | null;
  hierarchyPath: string | null;
  depth: number;
  isDirect?: boolean;
}

export const DIRECT_CONCEPT_ID = '__direct_overview__';
export const HIERARCHY_SEPARATOR = ' → ';

export function hasHierarchy(level: LessonLevel | null | undefined): boolean {
  return Boolean(level?.chapters && level.chapters.length > 0);
}

/**
 * Flattens all learning sections for a difficulty level in recommended learning order:
 * direct level sections first (focused/hybrid intro), then depth-first traversal of chapters and subtopics.
 */
export function flattenLevelSections(
  level: Pick<LessonLevel, 'sections' | 'chapters'> | null | undefined,
): FlattenedSectionEntry[] {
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

export function countHierarchyStats(
  level: Pick<LessonLevel, 'sections' | 'chapters'> | null | undefined,
): {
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

/**
 * Builds an ordered list of concept-level reading groups for a hierarchical (V2.1) level.
 * Each hierarchy node that owns direct learning sections becomes one concept page displaying
 * all of its sections together in their original imported order.
 */
export function buildConceptGroups(level: LessonLevel | null | undefined): ConceptGroup[] {
  if (!level) return [];
  const groups: ConceptGroup[] = [];

  if (level.sections && level.sections.length > 0) {
    groups.push({
      id: DIRECT_CONCEPT_ID,
      title: 'Overview',
      description: null,
      sections: level.sections,
      ancestorIds: [],
      ancestorTitles: [],
      chapterId: null,
      chapterTitle: null,
      hierarchyPath: null,
      depth: 0,
      isDirect: true,
    });
  }

  const visit = (
    node: LessonHierarchyNode,
    parentIds: string[],
    parentTitles: string[],
    chapterId: string,
    chapterTitle: string,
    depth: number,
  ) => {
    const currentIds = [...parentIds, node.id];
    const currentTitles = [...parentTitles, node.title];

    if (node.sections && node.sections.length > 0) {
      groups.push({
        id: node.id,
        title: node.title,
        description: node.description ?? null,
        sections: node.sections,
        ancestorIds: parentIds,
        ancestorTitles: parentTitles,
        chapterId,
        chapterTitle,
        hierarchyPath: currentTitles.join(HIERARCHY_SEPARATOR),
        depth,
      });
    }

    for (const sub of node.subtopics ?? []) {
      visit(sub, currentIds, currentTitles, chapterId, chapterTitle, depth + 1);
    }
  };

  for (const chapter of level.chapters ?? []) {
    visit(chapter, [], [], chapter.id, chapter.title, 0);
  }

  return groups;
}

export function findConceptForSection(
  groups: ConceptGroup[],
  sectionId: string,
): ConceptGroup | null {
  for (const group of groups) {
    if (group.sections.some((sec) => sec.id === sectionId)) {
      return group;
    }
  }
  return null;
}

export function computeConceptProgress(
  concept: ConceptGroup,
  completedIds: Set<string>,
): NodeProgressMetrics {
  const leafIds = new Set(concept.sections.map((s) => s.id));
  const total = leafIds.size;
  let completed = 0;
  for (const id of leafIds) {
    if (completedIds.has(id)) completed += 1;
  }
  const percent = total > 0 ? Math.round((completed / total) * 100) : 0;
  return { completed, total, percent };
}

/**
 * Returns IDs of chapter / parent container nodes that have child subtopics,
 * used as default expanded IDs so chapters & concepts are visible while
 * individual learning subsections inside concepts stay collapsed by default.
 */
export function collectDefaultExpandedNodeIds(
  chapters: LessonHierarchyNode[] | undefined,
): string[] {
  if (!chapters || chapters.length === 0) return [];
  const ids: string[] = [];
  const visit = (node: LessonHierarchyNode) => {
    if (node.subtopics && node.subtopics.length > 0) {
      ids.push(node.id);
      for (const sub of node.subtopics) {
        visit(sub);
      }
    }
  };
  for (const ch of chapters) visit(ch);
  return ids;
}
