export type AssessmentCategory = 'mcq' | 'code_snippets' | 'scenario_based';
export type AssessmentQuestionType =
  | 'single_choice'
  | 'multiple_choice'
  | 'typed_output'
  | 'scenario_descriptive';
export type AttemptStatus = 'InProgress' | 'AwaitingSelfEvaluation' | 'Completed';
export type ScoringMethod = 'Automatic' | 'SelfAssessed';
export type ScenarioSelfEvalRating = 'fully_correct' | 'partially_correct' | 'incorrect';

export interface AssessmentValidationIssue {
  path: string;
  code: string;
  message: string;
}

export interface AssessmentCodeSnippet {
  label?: string | null;
  language: string;
  code: string;
}

export interface AssessmentOption {
  id: string;
  text: string;
  codeSnippet?: AssessmentCodeSnippet | null;
}

export interface AssessmentDiagram {
  format: string;
  caption?: string | null;
  source: string;
}

export interface AssessmentTable {
  caption?: string | null;
  headers: string[];
  rows: string[][];
}

export interface SanitizedQuestion {
  id: string;
  type: AssessmentQuestionType;
  question: string;
  context?: string | null;
  requirements?: string[] | null;
  constraints?: string[] | null;
  codeSnippets?: AssessmentCodeSnippet[] | null;
  diagram?: AssessmentDiagram | null;
  tables?: AssessmentTable[] | null;
  options?: AssessmentOption[] | null;
  caseSensitive: boolean;
  answerPlaceholder?: string | null;
  marks: number;
}

export interface LearnerAnswer {
  selectedOptionIds?: string[] | null;
  typedAnswer?: string | null;
  scenarioAnswer?: string | null;
}

export interface GradedQuestionResult {
  questionId: string;
  questionType: AssessmentQuestionType;
  outcome: 'correct' | 'partially_correct' | 'incorrect' | 'unanswered' | 'pending_self_eval';
  earnedMarks: number;
  availableMarks: number;
  learnerAnswer?: LearnerAnswer | null;
  correctOptionIds?: string[] | null;
  acceptableAnswers?: string[] | null;
  referenceSolution?: string | null;
  explanation: string;
  evaluationCriteria?: string[] | null;
  expectedDecisions?: string[] | null;
  alternativeApproaches?: string[] | null;
  tradeOffs?: string[] | null;
  commonMistakes?: string[] | null;
  selfEvaluationRating?: ScenarioSelfEvalRating | null;
}

export interface IndependentAssessmentSummary {
  id: string;
  subjectName: string;
  category: AssessmentCategory;
  title: string;
  suggestedTopic?: string | null;
  description?: string | null;
  difficulty: string;
  estimatedMinutes?: number | null;
  passingPercentage?: number | null;
  questionCount: number;
  totalMarks: number;
  attemptCount: number;
  latestScorePercent: number | null;
  bestScorePercent: number | null;
  latestScoringMethod?: ScoringMethod | null;
  activeAttemptId?: string | null;
  activeAttemptStatus?: AttemptStatus | null;
  createdAtUtc: string;
  lastAttemptAtUtc?: string | null;
}

export interface AssessmentPreviewResponse {
  subjectName: string;
  title: string;
  category: string;
  suggestedTopic?: string | null;
  description?: string | null;
  difficulty: string;
  questionCount: number;
  totalMarks: number;
  passingPercentage?: number | null;
  estimatedMinutes?: number | null;
  instructions?: string | null;
  schemaVersion: string;
  isValid: boolean;
  errors: AssessmentValidationIssue[];
}

export interface AttemptWorkspaceResponse {
  attemptId: string;
  assessmentId: string;
  attemptNumber: number;
  subjectName: string;
  assessmentTitle: string;
  category: AssessmentCategory;
  difficulty: string;
  instructions?: string | null;
  passingPercentage?: number | null;
  estimatedMinutes?: number | null;
  status: AttemptStatus;
  scoringMethod: ScoringMethod;
  currentQuestionIndex: number;
  elapsedSeconds: number;
  totalQuestions: number;
  totalMarks: number;
  concurrencyVersion: number;
  startedAtUtc: string;
  lastSavedAtUtc: string;
  questions: SanitizedQuestion[];
  answers: Record<string, LearnerAnswer>;
  flaggedQuestionIds: string[];
}

export interface AttemptResultResponse {
  attemptId: string;
  assessmentId: string;
  attemptNumber: number;
  subjectName: string;
  assessmentTitle: string;
  category: AssessmentCategory;
  difficulty: string;
  passingPercentage?: number | null;
  status: AttemptStatus;
  scoringMethod: ScoringMethod;
  totalQuestions: number;
  answeredCount: number;
  correctCount: number;
  partiallyCorrectCount: number;
  incorrectCount: number;
  unansweredCount: number;
  earnedMarks: number;
  totalMarks: number;
  scorePercent: number;
  passed: boolean | null;
  elapsedSeconds: number;
  startedAtUtc: string;
  submittedAtUtc?: string | null;
  completedAtUtc?: string | null;
  questions: SanitizedQuestion[];
  questionResults: GradedQuestionResult[];
  assessmentIsRemoved: boolean;
}

export interface AssessmentHistoryItem {
  attemptId: string;
  assessmentId: string;
  subjectName: string;
  assessmentTitle: string;
  category: AssessmentCategory;
  difficulty: string;
  attemptNumber: number;
  status: AttemptStatus;
  scoringMethod: ScoringMethod;
  earnedMarks: number;
  totalMarks: number;
  scorePercent: number;
  correctCount: number;
  partiallyCorrectCount: number;
  incorrectCount: number;
  unansweredCount: number;
  passed: boolean | null;
  elapsedSeconds: number;
  startedAtUtc: string;
  completedAtUtc?: string | null;
  assessmentIsRemoved: boolean;
}

export interface SubjectHistoryGroup {
  subjectName: string;
  subjectNameNormalized: string;
  totalAttempts: number;
  completedAttempts: number;
  latestScorePercent: number | null;
  bestScorePercent: number | null;
  lastActivityAtUtc: string;
  attempts: AssessmentHistoryItem[];
}

export interface PersonalAssessmentAnalytics {
  totalUploadedAssessments: number;
  totalAttempts: number;
  completedAttempts: number;
  inProgressAttempts: number;
  awaitingSelfEvalAttempts: number;
  averageAutoScorePercent: number | null;
  averageSelfAssessedScorePercent: number | null;
  byCategory: {
    category: AssessmentCategory;
    displayLabel: string;
    completedAttempts: number;
    latestScorePercent: number | null;
    bestScorePercent: number | null;
    scoringMethod: ScoringMethod;
  }[];
  bySubject: {
    subjectName: string;
    attemptCount: number;
    completedCount: number;
    latestScorePercent: number | null;
    bestScorePercent: number | null;
    lastActivityAtUtc: string;
  }[];
}
