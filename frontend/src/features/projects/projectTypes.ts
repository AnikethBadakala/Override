export type ProjectDifficulty = 'beginner' | 'intermediate' | 'advanced';
export type ProjectLanguage = 'dotnet' | 'python';

export interface ProjectCategoryItem {
  id: string;
  name: string;
  slug: string;
  description: string | null;
  displayOrder: number;
  isArchived: boolean;
  projectCount: number;
}

export interface ProjectCardItem {
  id: string;
  title: string;
  slug: string;
  shortDescription: string;
  categoryId: string;
  categoryName: string;
  difficulty: ProjectDifficulty;
  estimatedHours: number;
  supportedLanguages: ProjectLanguage[];
  technologies: string[];
  tags: string[];
  hasZeroCostPath: boolean;
  publishedRevision: number;
  selectedLanguage: ProjectLanguage | null;
  progressStatus: 'NotStarted' | 'InProgress' | 'Completed';
  progressPercent: number;
  isBookmarked: boolean;
  updatedAtUtc: string;
}

export interface ProjectPackageItem {
  id: string;
  projectId: string;
  projectRevisionId: string;
  packageKind: 'source' | 'resource';
  language: ProjectLanguage | null;
  resourceKey: string | null;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  sha256Checksum: string;
  entryCount: number;
  createdAtUtc: string;
}

export interface ProjectPrerequisiteConcept {
  name: string;
  summary: string;
  whyItMatters?: string;
  level?: string;
  essential?: boolean;
}

export interface ProjectPrerequisiteGroup {
  id: string;
  title: string;
  concepts: ProjectPrerequisiteConcept[];
}

export interface ProjectContentBlock {
  id?: string;
  type: 'markdown' | 'code' | 'mermaid' | 'callout' | 'table' | 'expectedOutput' | 'checklist' | 'challenge' | 'note';
  title?: string;
  content?: string;
  markdown?: string;
  code?: string;
  language?: string;
  fileName?: string;
  caption?: string;
  mermaid?: string;
  tone?: string;
  headers?: string[];
  rows?: string[][];
  items?: string[];
  problem?: string;
  requirements?: string[];
  constraints?: string[];
  hints?: string[];
  solution?: string;
  expectedOutput?: string;
}

export interface ProjectTask {
  id: string;
  title: string;
  scope?: 'common' | ProjectLanguage;
  optional?: boolean;
  summary?: string;
  blocks?: ProjectContentBlock[];
}

export interface ProjectMilestone {
  id: string;
  title: string;
  phase?: string;
  scope: 'common' | ProjectLanguage;
  summary?: string;
  estimatedMinutes?: number;
  tasks: ProjectTask[];
}

export interface ProjectImplementationGuide {
  summary: string;
  environmentSetup?: string;
  repositoryStructure?: string;
  testingGuide?: string;
  deploymentGuide?: string;
  sourcePackageKey?: string;
}

export interface ProjectDocument {
  schemaVersion: string;
  title: string;
  shortDescription: string;
  category?: string;
  tags?: string[];
  difficulty: ProjectDifficulty;
  estimatedHours: number;
  objectives: string[];
  requirements?: {
    functional?: string[];
    nonFunctional?: string[];
  };
  technologies?: string[];
  costGuide: {
    hasZeroCostPath: boolean;
    summary?: string;
    tools?: Array<{
      name: string;
      tier: string;
      localAlternative?: string;
      notes?: string;
    }>;
  };
  prerequisites: {
    common?: ProjectPrerequisiteGroup[];
    dotnet?: ProjectPrerequisiteGroup[];
    python?: ProjectPrerequisiteGroup[];
  };
  architectureSummary?: string;
  implementations: {
    dotnet: ProjectImplementationGuide;
    python: ProjectImplementationGuide;
  };
  milestones: ProjectMilestone[];
  documentation?: string;
  resources?: Array<{
    key: string;
    name: string;
    description?: string;
    kind?: string;
  }>;
}

export interface ProjectDetailResponse {
  projectId: string;
  revisionId: string;
  revision: number;
  title: string;
  shortDescription: string;
  categoryId: string;
  categoryName: string;
  difficulty: ProjectDifficulty;
  estimatedHours: number;
  hasZeroCostPath: boolean;
  technologies: string[];
  tags: string[];
  publishedAtUtc: string | null;
  isBookmarked: boolean;
  enrollment: {
    selectedLanguage: ProjectLanguage;
    currentRevision: number;
    startedAtUtc: string;
    lastAccessedAtUtc: string;
    completedAtUtc: string | null;
  } | null;
  completedTaskIdsByLanguage: {
    dotnet: string[];
    python: string[];
  };
  historicalArchivedTaskCounts?: {
    dotnet: number;
    python: number;
  };
  packages: ProjectPackageItem[];
  document: ProjectDocument;
}

export interface ProjectBookmarkItem {
  id: string;
  projectId: string;
  title: string;
  categoryName: string;
  difficulty: ProjectDifficulty;
  estimatedHours: number;
  availability: 'Available' | 'Archived' | 'Unavailable';
  createdAtUtc: string;
}

export interface UserProjectHistoryItem {
  projectId: string;
  title: string;
  categoryName: string;
  difficulty: ProjectDifficulty;
  selectedLanguage: ProjectLanguage;
  status: 'Started' | 'InProgress' | 'Completed';
  progressPercent: number;
  completedTasks: number;
  remainingTasks: number;
  isContentUnavailable: boolean;
  startedAtUtc: string;
  lastAccessedAtUtc: string;
  completedAtUtc: string | null;
}

export interface AdminProjectSummary {
  id: string;
  title: string;
  categoryId: string;
  categoryName: string;
  difficulty: ProjectDifficulty;
  estimatedHours: number;
  hasZeroCostPath: boolean;
  contentStatus: string;
  isArchived: boolean;
  isContentDeleted: boolean;
  activePublishedRevisionId: string | null;
  activePublishedRevision: number | null;
  latestDraftRevisionId: string | null;
  latestDraftRevision: number | null;
  totalRevisions: number;
  hasDotNetPackage: boolean;
  hasPythonPackage: boolean;
  packageCount: number;
  updatedAtUtc: string;
}

export interface AdminProjectRevisionItem {
  id: string;
  projectId: string;
  revision: number;
  title: string;
  schemaVersion: string;
  status: string;
  isActivePublished: boolean;
  payloadPurged?: boolean;
  payloadPurgedAtUtc?: string | null;
  publishedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  hasSourceMarkdown?: boolean;
  sourceMarkdownFileName?: string | null;
  packages: ProjectPackageItem[];
}

export interface PublishedProjectConversionPrompt {
  category: string;
  name: string;
  description: string | null;
  revisionNumber: number;
  templateContent: string;
  publishedAtUtc: string;
  placeholders: string[];
}

export interface AdminProjectConversionPromptDetail {
  id: string;
  category: string;
  name: string;
  description: string | null;
  isActive: boolean;
  activeRevisionId: string | null;
  activeRevisionNumber: number | null;
  updatedAtUtc: string;
  requiredPlaceholders: string[];
  revisions: Array<{
    id: string;
    revisionNumber: number;
    status: string;
    changeSummary: string | null;
    templateContent: string;
    isActivePublished: boolean;
    publishedAtUtc: string | null;
    createdAtUtc: string;
    updatedAtUtc: string;
  }>;
}

export interface ProjectAnalyticsResponse {
  totalStarted: number;
  inProgressCount: number;
  completedCount: number;
  dotnetCount: number;
  pythonCount: number;
  records: Array<{
    userId: string;
    learnerName: string;
    projectId: string;
    projectTitle: string;
    selectedLanguage: ProjectLanguage;
    currentRevision: number;
    completedTasks: number;
    status: string;
    startedAtUtc: string;
    lastAccessedAtUtc: string;
    completedAtUtc: string | null;
  }>;
}
