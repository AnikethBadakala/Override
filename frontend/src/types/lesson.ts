import type { DifficultyLevel } from './catalog';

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
