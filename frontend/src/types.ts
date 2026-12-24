// Shared frontend domain types (merged from types/api, quote, catalog, lesson).

export interface HealthResponse {
  status: string;
  service: string;
  environment: string;
  timestampUtc: string;
  version: string;
}

export interface ReadinessResponse {
  status: 'ready' | 'unready';
  database: 'connected' | 'unavailable' | 'not_configured';
  timestampUtc: string;
}

export type AppRole = 'Learner' | 'Admin';

export interface CurrentUser {
  userId: string;
  displayName: string;
  role: AppRole;
}

export interface UserProfile {
  id: string;
  displayName: string;
  avatarUrl: string | null;
  bio: string | null;
  role: AppRole;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface UpdateProfileInput {
  displayName: string;
  bio?: string | null;
  avatarUrl?: string | null;
}

export interface AdminUserSummary {
  id: string;
  displayName: string;
  role: AppRole;
  isActive: boolean;
  lastLoginAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface ReplaceAccessIdResponse {
  user: AdminUserSummary;
  revokedSessions: number;
}

export type QuoteCategory = 'anime' | 'personal';

export interface QuoteItem {
  id: string;
  text: string;
  character: string | null;
  anime: string | null;
  context: string | null;
  category: QuoteCategory;
  enabled: boolean;
  attributionVerified: boolean;
}

export type AvailabilityStatus = 'Available' | 'Coming Soon';
export type ProgressStatus = 'Not Started' | 'In Progress' | 'Completed';
export type DifficultyLevel = 'beginner' | 'intermediate' | 'advanced';

export interface CatalogSubtopic {
  nodeId: string;
  parentId: string;
  sequence: string;
  name: string;
  coveredByPilot?: boolean;
}

export interface CatalogTopic {
  nodeId: string;
  parentId: string;
  trackId: string;
  moduleId: string;
  sequence: string;
  name: string;
  description: string;
  difficulty: DifficultyLevel[];
  availability: AvailabilityStatus;
  progress: ProgressStatus;
  estimatedMinutes: number;
  prerequisiteIds: string[];
  subtopics: CatalogSubtopic[];
  hasLesson?: boolean;
}

export interface CatalogModule {
  nodeId: string;
  parentId: string;
  sequence: string;
  globalOrder: number;
  name: string;
  topics: CatalogTopic[];
}

export interface CatalogTrack {
  nodeId: string;
  sequence: string;
  name: string;
  description: string;
  accent: 'lavender' | 'peach' | 'mint' | 'sky' | 'amber' | 'coral';
  topicCountLabel: string;
  modules: CatalogModule[];
}

export type SectionKind =
  | 'what'
  | 'why'
  | 'how'
  | 'examples'
  | 'deep-dive'
  | 'common-mistakes'
  | 'practice'
  | 'interview'
  | 'summary';

export interface LessonSource {
  name: string;
  locator: string;
}

export interface AssessmentQuestion {
  id: string;
  question: string;
  options: string[];
  correctIndex: number;
  explanation: string;
}

export interface LessonAssessment {
  passPercent: number;
  questions: AssessmentQuestion[];
}

export interface MarkdownBlock {
  id: string;
  type: 'markdown';
  text: string;
}

export interface CodeBlockData {
  id: string;
  type: 'code';
  language: string;
  code: string;
  explanation: string;
  runInstructions: string;
}

export interface MermaidBlockData {
  id: string;
  type: 'mermaid';
  diagram: string;
  description: string;
}

export interface ExerciseBlockData {
  id: string;
  type: 'exercise';
  scenario: string;
  requirements: string[];
  hints: string[];
  solution: string;
}

export interface InterviewBlockData {
  id: string;
  type: 'interview';
  question: string;
  answer: string;
}

export interface FlashcardBlockData {
  id: string;
  type: 'flashcard';
  front: string;
  back: string;
}

export interface SimulationBlockData {
  id: string;
  type: 'simulation';
  component: string;
  config: {
    initialValue: number;
    updatedValue: number;
    [key: string]: unknown;
  };
}

export interface McqBlockData {
  id: string;
  type: 'mcq';
  question: AssessmentQuestion;
}

export interface PdfBlockData {
  id: string;
  type: 'pdf';
  assetKey: string;
  title: string;
}

export interface UnknownBlockData {
  id: string;
  type: string;
  [key: string]: unknown;
}

export type LessonBlock =
  | MarkdownBlock
  | CodeBlockData
  | MermaidBlockData
  | ExerciseBlockData
  | InterviewBlockData
  | FlashcardBlockData
  | SimulationBlockData
  | McqBlockData
  | PdfBlockData
  | UnknownBlockData;

export interface LessonSection {
  id: string;
  kind: SectionKind;
  title: string;
  blocks: LessonBlock[];
}

export interface LessonLevel {
  level: DifficultyLevel;
  objectives: string[];
  estimatedMinutes: number;
  sections: LessonSection[];
  assessment: LessonAssessment;
}

export interface LessonDocument {
  schemaVersion: '1.0';
  topicId: string;
  title: string;
  revision: number;
  tags: string[];
  prerequisiteIds: string[];
  coveredSubtopicIds: string[];
  sources: LessonSource[];
  levels: LessonLevel[];
}
