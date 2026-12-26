import type { AssessmentCategory } from './assessmentTypes';

export interface PublishedPromptSummary {
  category: AssessmentCategory;
  categoryLabel: string;
  name: string;
  description: string | null;
  isAvailable: boolean;
  revisionNumber: number | null;
  updatedAtUtc: string | null;
}

export interface PublishedPromptDetail {
  category: AssessmentCategory;
  categoryLabel: string;
  name: string;
  description: string | null;
  revisionNumber: number;
  templateContent: string;
  publishedAtUtc: string;
  placeholders: string[];
  maxQuestions: number;
}

export interface PromptValidationIssue {
  code: string;
  message: string;
}

export interface PromptValidationResult {
  isValid: boolean;
  eligibleForPublish: boolean;
  errors: PromptValidationIssue[];
  foundPlaceholders: string[];
  missingPlaceholders: string[];
  unsupportedPlaceholders: string[];
}

export interface AdminPromptTemplateSummary {
  id: string;
  category: AssessmentCategory;
  categoryLabel: string;
  name: string;
  description: string | null;
  isActive: boolean;
  publicationStatus: string;
  activeRevisionNumber: number | null;
  latestRevisionNumber: number;
  revisionCount: number;
  updatedAtUtc: string;
}

export interface AdminPromptRevision {
  id: string;
  revisionNumber: number;
  status: string;
  changeSummary: string | null;
  templateContent: string;
  isActivePublished: boolean;
  publishedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface AdminPromptTemplateDetail {
  id: string;
  category: AssessmentCategory;
  categoryLabel: string;
  name: string;
  description: string | null;
  isActive: boolean;
  activeRevisionId: string | null;
  activeRevisionNumber: number | null;
  updatedAtUtc: string;
  requiredPlaceholders: string[];
  revisions: AdminPromptRevision[];
}

export interface PromptPreviewSampleInput {
  subject?: string;
  difficulty?: string;
  experienceYears?: string;
  questionCount?: number;
  programmingLanguage?: string;
  focusAreas?: string;
}

export interface PromptPreviewResponse {
  validation: PromptValidationResult;
  renderedPrompt: string;
  unresolvedPlaceholders: string[];
  sampleValuesUsed: Record<string, string>;
}
