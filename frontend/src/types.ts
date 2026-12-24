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
  correctIndex?: number;
  explanation?: string;
}

export interface LessonAssessment {
  passPercent: number;
  questions: AssessmentQuestion[];
}

export interface PagedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface LearnerCatalogStats {
  tracks: number;
  modules: number;
  topics: number;
  subtopics: number;
  availableLessons: number;
}

export interface ApiCatalogTrack {
  id: string;
  sequence: string;
  name: string;
  moduleCount: number;
  topicCount: number;
  availableTopicCount: number;
}

export interface ApiCatalogModule {
  id: string;
  trackId: string;
  sequence: string;
  globalOrder: number | null;
  name: string;
  topicCount: number;
  availableTopicCount: number;
  prerequisiteNames: string[];
}

export interface ApiCatalogTopic {
  id: string;
  moduleId: string;
  trackName: string | null;
  moduleName: string | null;
  sequence: string;
  name: string;
  learningObjectives: string | null;
  availability: AvailabilityStatus;
  subtopicCount: number;
  availableLevels: DifficultyLevel[];
  estimatedMinutes: number | null;
  prerequisiteNames: string[];
}

export interface ApiCatalogSubtopic {
  id: string;
  sequence: string;
  name: string;
  coveredByLesson: boolean;
}

export interface ApiCatalogTopicDetail {
  id: string;
  trackId: string | null;
  trackName: string | null;
  moduleId: string | null;
  moduleName: string | null;
  sequence: string;
  name: string;
  learningObjectives: string | null;
  availability: AvailabilityStatus;
  subtopicCount: number;
  availableLevels: DifficultyLevel[];
  estimatedMinutes: number | null;
  publishedRevision: number | null;
  publishedAtUtc: string | null;
  prerequisites: { name: string; nodeType: string }[];
}

export interface LearnerLessonResponse {
  lessonId: string;
  topicId: string;
  title: string;
  revision: number;
  trackName: string | null;
  moduleName: string | null;
  sequence: string | null;
  publishedAtUtc: string | null;
  gradingAvailable: boolean;
  document: LessonDocument;
}

export interface AdminCatalogStats {
  root: number;
  tracks: number;
  modules: number;
  topics: number;
  subtopics: number;
  sourceRecords: number;
  totalNodes: number;
  prerequisiteLinks: number;
  availableLessons: number;
  draftLessons: number;
  totalLessonRevisions: number;
}

export interface AdminTopicAvailabilityItem {
  topicId: string;
  sequence: string;
  title: string;
  trackName: string | null;
  moduleName: string | null;
  availability: AvailabilityStatus;
  activePublishedRevision: number | null;
  draftCount: number;
  totalRevisions: number;
}

export interface CatalogValidationResponse {
  valid: boolean;
  fileName: string;
  contentHash: string;
  totalRecords: number;
  totalPrerequisites: number;
  countsByType: Record<string, number>;
  expectedCountsByType: Record<string, number>;
  discrepancies: string[];
  errors: string[];
  warnings: string[];
}

export interface CatalogPreviewResponse {
  valid: boolean;
  contentHash: string;
  totalRecords: number;
  totalPrerequisites: number;
  countsByType: Record<string, number>;
  expectedCountsByType: Record<string, number>;
  discrepancies: string[];
  newNodes: number;
  unchangedNodes: number;
  newPrerequisites: number;
  errors: string[];
  warnings: string[];
  conflicts: string[];
}

export interface CatalogImportResponse {
  status: string;
  contentHash: string;
  totalRecords: number;
  insertedNodes: number;
  unchangedNodes: number;
  insertedPrerequisites: number;
  countsByType: Record<string, number>;
  discrepancies: string[];
  errors: string[];
  warnings: string[];
  conflicts: string[];
  message: string;
}

export interface ImportHistoryItem {
  id: string;
  importType: string;
  sourceName: string;
  contentHash: string | null;
  status: string;
  recordsProcessed: number;
  recordsFailed: number;
  errorDetailsJson: string | null;
  startedAtUtc: string;
  completedAtUtc: string | null;
}

export interface ServerLessonValidationSummary {
  topicId: string;
  title: string;
  revision: number;
  schemaVersion: string;
  levelCount: number;
  sectionCount: number;
  blockCount: number;
  questionCount: number;
  coveredSubtopicCount: number;
  contentHash: string;
  identicalRevisionExists: boolean;
  duplicateRevisionConflict: boolean;
}

export interface ServerLessonValidationItem {
  fileName: string;
  valid: boolean;
  errors: string[];
  warnings: string[];
  summary: ServerLessonValidationSummary | null;
}

export interface LessonImportOutcomeItem {
  fileName: string;
  status: string;
  lessonId: string | null;
  topicId: string | null;
  title: string | null;
  revision: number | null;
  contentHash: string | null;
  errors: string[];
  warnings: string[];
  message: string;
}

export interface BulkLessonImportResponse {
  totalFiles: number;
  succeededCount: number;
  noOpCount: number;
  conflictCount: number;
  failedCount: number;
  results: LessonImportOutcomeItem[];
}

export interface AdminLessonSummary {
  id: string;
  topicId: string;
  title: string;
  revision: number;
  schemaVersion: string;
  status: 'Draft' | 'Published';
  isActivePublished: boolean;
  levels: DifficultyLevel[];
  contentHash: string;
  publishedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface AdminLessonDetail extends AdminLessonSummary {
  document: LessonDocument;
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

// =========================================================
// Phase 5 Learning Domain Types
// =========================================================

export interface TopicProgressSummary {
  topicId: string;
  topicTitle: string;
  trackName: string | null;
  moduleName: string | null;
  difficultyLevel: DifficultyLevel;
  lessonRevision: number;
  status: 'NotStarted' | 'InProgress' | 'Completed';
  needsRevision: boolean;
  isMastered: boolean;
  lastCompletedAtUtc: string | null;
  updatedAtUtc: string;
}

export interface TopicProgressDetail {
  topicId: string;
  difficultyLevel: DifficultyLevel;
  lessonRevision: number;
  status: 'NotStarted' | 'InProgress' | 'Completed';
  isMastered: boolean;
  completedSectionIds: string[];
  completedObjectiveIndices: number[];
  lastVisitedSectionId: string | null;
  passedLevels: DifficultyLevel[];
  latestBestScorePercent: number;
}

export interface AssessmentQuestionFeedback {
  questionId: string;
  selectedIndex: number;
  correctIndex: number;
  isCorrect: boolean;
  explanation: string;
}

export interface AssessmentSubmitResult {
  attemptId: string;
  topicId: string;
  lessonId: string;
  difficultyLevel: DifficultyLevel;
  lessonRevision: number;
  scorePercent: number;
  passPercent: number;
  passed: boolean;
  correctCount: number;
  totalCount: number;
  xpAwarded: number;
  topicMasteredNow: boolean;
  nextRevisionDueAtUtc: string | null;
  submittedAtUtc: string;
  feedback: AssessmentQuestionFeedback[];
}

export interface AssessmentAttemptSummary {
  id: string;
  topicId: string;
  topicTitle: string;
  difficultyLevel: DifficultyLevel;
  lessonRevision: number;
  scorePercent: number;
  passPercent: number;
  passed: boolean;
  correctCount: number;
  totalCount: number;
  submittedAtUtc: string;
}

export interface BookmarkItem {
  id: string;
  topicId: string;
  topicTitle: string;
  trackName: string | null;
  moduleName: string | null;
  availability: AvailabilityStatus;
  createdAtUtc: string;
}

export interface PersonalNoteItem {
  id: string;
  topicId: string;
  topicTitle: string;
  sectionId: string | null;
  content: string;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface RoadmapSummary {
  id: string;
  slug: string;
  title: string;
  description: string | null;
  isEnrolled: boolean;
  enrolledAtUtc: string | null;
  totalTopics: number;
  availableTopics: number;
  completedTopics: number;
  progressPercent: number;
  nextTopicId: string | null;
  nextTopicTitle: string | null;
}

export interface RoadmapTopicItem {
  topicId: string;
  sequence: string;
  title: string;
  moduleName: string | null;
  sortOrder: number;
  isRequired: boolean;
  availability: AvailabilityStatus;
  progressStatus: 'NotStarted' | 'InProgress' | 'Completed';
  isMastered: boolean;
  prerequisiteNames: string[];
}

export interface RoadmapDetail {
  id: string;
  title: string;
  description: string | null;
  isEnrolled: boolean;
  totalTopics: number;
  availableTopics: number;
  completedTopics: number;
  progressPercent: number;
  nextTopicId: string | null;
  nextTopicTitle: string | null;
  topics: RoadmapTopicItem[];
}

export interface RevisionItem {
  id: string;
  topicId: string;
  topicTitle: string;
  difficultyLevel: DifficultyLevel;
  lessonRevision: number;
  dueAtUtc: string;
  intervalDays: number;
  easeFactor: number;
  repetitionCount: number;
  reason: string;
  status: 'overdue' | 'due' | 'upcoming';
  lastReviewedAtUtc: string | null;
}

export interface RevisionListResponse {
  overdueCount: number;
  dueCount: number;
  upcomingCount: number;
  items: RevisionItem[];
}

export interface AchievementItem {
  id: string;
  title: string;
  description: string;
  unlocked: boolean;
  progress: number;
  target: number;
}

export interface WeeklyActivityDay {
  day: string;
  date: string;
  minutes: number;
  count: number;
}

export interface RecentActivityItem {
  id: string;
  activityType: string;
  label: string;
  occurredAtUtc: string;
}

export interface ContinueLearningInfo {
  topicId: string;
  topicTitle: string;
  difficultyLevel: DifficultyLevel;
  lastSectionId: string | null;
  trackName: string | null;
  moduleName: string | null;
}

export interface DashboardSummary {
  totalXp: number;
  level: number;
  currentLevelXp: number;
  nextLevelXp: number;
  levelProgressPercent: number;
  currentStreak: number;
  longestStreak: number;
  topicsMastered: number;
  totalPublishedLessons: number;
  overallProgressPercent: number;
  pendingRevisionCount: number;
  overdueRevisionCount: number;
  continueLearning: ContinueLearningInfo | null;
  weeklyActivity: WeeklyActivityDay[];
  activeRoadmaps: RoadmapSummary[];
  pendingRevisions: RevisionItem[];
  recentActivity: RecentActivityItem[];
  achievements: AchievementItem[];
}

export interface TopicSuggestionItem {
  id: string;
  userId: string;
  submittedByName: string;
  title: string;
  description: string;
  suggestedTrack: string | null;
  status: 'Pending' | 'Approved' | 'Rejected' | 'Implemented';
  adminNotes: string | null;
  reviewedAtUtc: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}
