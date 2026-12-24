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
