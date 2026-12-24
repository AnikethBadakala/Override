import type { LessonDocument } from '../types/lesson';

export interface LessonValidationResult {
  valid: boolean;
  errors: string[];
  warnings: string[];
  summary?: {
    topicId: string;
    title: string;
    revision: number;
    levelCount: number;
    sectionCount: number;
    blockCount: number;
    questionCount: number;
    coveredSubtopicCount: number;
  };
}

const KNOWN_BLOCK_TYPES = new Set([
  'markdown',
  'code',
  'mermaid',
  'exercise',
  'interview',
  'flashcard',
  'simulation',
  'mcq',
  'pdf',
]);

const KNOWN_SIMULATIONS = new Set(['cap-partition-v1']);
const ID_PATTERN = /^OVR-[A-F0-9]{16}$/;
const VALID_LEVELS = new Set(['beginner', 'intermediate', 'advanced']);

/**
 * Client-side mock validator matching docs/catalog/lesson.schema.json rules.
 * Production validation and publishing will execute server-side in a later phase.
 */
export function validateLessonJson(raw: unknown): LessonValidationResult {
  const errors: string[] = [];
  const warnings: string[] = [];

  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) {
    return { valid: false, errors: ['Root value must be a JSON object.'], warnings };
  }

  const doc = raw as Record<string, unknown>;

  if (doc.schemaVersion !== '1.0') {
    errors.push('schemaVersion must be "1.0".');
  }
  if (typeof doc.topicId !== 'string' || !ID_PATTERN.test(doc.topicId)) {
    errors.push('topicId must match ^OVR-[A-F0-9]{16}$.');
  }
  if (typeof doc.title !== 'string' || doc.title.trim().length === 0) {
    errors.push('title must be a non-empty string.');
  }
  if (typeof doc.revision !== 'number' || !Number.isInteger(doc.revision) || doc.revision < 1) {
    errors.push('revision must be an integer >= 1.');
  }
  if (!Array.isArray(doc.sources) || doc.sources.length < 1) {
    errors.push('sources must contain at least 1 entry.');
  }
  if (!Array.isArray(doc.levels) || doc.levels.length < 1 || doc.levels.length > 3) {
    errors.push('levels must contain 1 to 3 difficulty levels.');
  }

  const seenLevels = new Set<string>();
  const seenSectionIds = new Set<string>();
  const seenBlockIds = new Set<string>();
  const seenQuestionIds = new Set<string>();

  let sectionCount = 0;
  let blockCount = 0;
  let questionCount = 0;

  if (Array.isArray(doc.levels)) {
    for (const lvlRaw of doc.levels) {
      if (!lvlRaw || typeof lvlRaw !== 'object') {
        errors.push('Each level entry must be an object.');
        continue;
      }
      const lvl = lvlRaw as Record<string, unknown>;
      const levelName = typeof lvl.level === 'string' ? lvl.level : '';
      if (!VALID_LEVELS.has(levelName)) {
        errors.push(`Invalid level "${levelName}". Must be beginner, intermediate, or advanced.`);
      } else if (seenLevels.has(levelName)) {
        errors.push(`Duplicate level "${levelName}" within lesson.`);
      }
      seenLevels.add(levelName);

      if (Array.isArray(lvl.sections)) {
        for (const secRaw of lvl.sections) {
          if (!secRaw || typeof secRaw !== 'object') continue;
          const sec = secRaw as Record<string, unknown>;
          sectionCount += 1;
          if (typeof sec.id === 'string') {
            if (seenSectionIds.has(sec.id)) errors.push(`Duplicate section id "${sec.id}".`);
            seenSectionIds.add(sec.id);
          } else {
            errors.push('Every section must have a string id.');
          }

          if (Array.isArray(sec.blocks)) {
            for (const blkRaw of sec.blocks) {
              if (!blkRaw || typeof blkRaw !== 'object') continue;
              const blk = blkRaw as Record<string, unknown>;
              blockCount += 1;
              if (typeof blk.id === 'string') {
                if (seenBlockIds.has(blk.id)) errors.push(`Duplicate block id "${blk.id}".`);
                seenBlockIds.add(blk.id);
              } else {
                errors.push('Every block must have a string id.');
              }

              const bType = typeof blk.type === 'string' ? blk.type : '';
              if (!KNOWN_BLOCK_TYPES.has(bType)) {
                errors.push(`Unknown block type "${bType}" (id: ${String(blk.id ?? '?')}).`);
              } else if (bType === 'simulation') {
                const comp = typeof blk.component === 'string' ? blk.component : '';
                if (!KNOWN_SIMULATIONS.has(comp)) {
                  errors.push(`Unsupported simulation component "${comp}".`);
                }
              }
            }
          }
        }
      } else {
        errors.push(`Level "${levelName}" must include a sections array.`);
      }

      const assessment = lvl.assessment as Record<string, unknown> | undefined;
      if (!assessment || !Array.isArray(assessment.questions)) {
        errors.push(`Level "${levelName}" must include an assessment with questions.`);
      } else {
        if (assessment.questions.length < 3) {
          errors.push(`Level "${levelName}" assessment must contain at least 3 questions.`);
        }
        const passPercent = assessment.passPercent;
        if (
          typeof passPercent !== 'number' ||
          !Number.isInteger(passPercent) ||
          passPercent < 1 ||
          passPercent > 100
        ) {
          errors.push(`Level "${levelName}" passPercent must be an integer between 1 and 100.`);
        }
        for (const qRaw of assessment.questions) {
          if (!qRaw || typeof qRaw !== 'object') continue;
          const q = qRaw as Record<string, unknown>;
          questionCount += 1;
          if (typeof q.id === 'string') {
            if (seenQuestionIds.has(q.id)) errors.push(`Duplicate question id "${q.id}".`);
            seenQuestionIds.add(q.id);
          }
          const options = Array.isArray(q.options) ? q.options : [];
          const idx = typeof q.correctIndex === 'number' ? q.correctIndex : -1;
          if (idx < 0 || idx >= options.length) {
            errors.push(`Question "${String(q.id ?? '?')}" has correctIndex out of range.`);
          }
        }
      }
    }
  }

  warnings.push('Catalog IDs, prerequisites, and asset keys are not verified against a live database in Phase 2.');

  const lesson = doc as unknown as LessonDocument;
  return {
    valid: errors.length === 0,
    errors,
    warnings,
    summary:
      typeof lesson.topicId === 'string' && typeof lesson.title === 'string'
        ? {
            topicId: lesson.topicId,
            title: lesson.title,
            revision: typeof lesson.revision === 'number' ? lesson.revision : 0,
            levelCount: Array.isArray(lesson.levels) ? lesson.levels.length : 0,
            sectionCount,
            blockCount,
            questionCount,
            coveredSubtopicCount: Array.isArray(lesson.coveredSubtopicIds)
              ? lesson.coveredSubtopicIds.length
              : 0,
          }
        : undefined,
  };
}
