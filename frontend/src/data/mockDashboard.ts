export const MOCK_USER_STATS = {
  displayName: 'Engineer',
  streakDays: 9,
  xp: 2480,
  level: 7,
  xpForCurrentLevel: 2000,
  xpForNextLevel: 3000,
  topicsMastered: 2,
  topicsInProgress: 1,
  overallProgressPercent: 24,
  weeklyMinutesTotal: 315,
};

export const WEEKLY_ACTIVITY = [
  { day: 'Mon', minutes: 45, xp: 180 },
  { day: 'Tue', minutes: 30, xp: 120 },
  { day: 'Wed', minutes: 60, xp: 240 },
  { day: 'Thu', minutes: 40, xp: 160 },
  { day: 'Fri', minutes: 75, xp: 300 },
  { day: 'Sat', minutes: 35, xp: 140 },
  { day: 'Sun', minutes: 30, xp: 120 },
];

export const PENDING_REVISIONS = [
  {
    id: 'rev-1',
    topicId: 'OVR-4825AC2CCDC0A06E',
    topicTitle: 'CAP Theorem',
    sectionTitle: 'CP vs AP Trade-offs',
    dueLabel: 'Due today',
    urgency: 'high' as const,
  },
  {
    id: 'rev-2',
    topicId: 'OVR-0B63F54EC5998095',
    topicTitle: 'Git Merge vs Git Rebase',
    sectionTitle: 'Branch History Preservation',
    dueLabel: 'Due in 2 days',
    urgency: 'medium' as const,
  },
  {
    id: 'rev-3',
    topicId: 'OVR-37703EC106AB1E32',
    topicTitle: 'Git Reset vs Git Revert',
    sectionTitle: 'Undo Commit Safety',
    dueLabel: 'Due in 4 days',
    urgency: 'low' as const,
  },
];

export const RECENT_ACTIVITY = [
  {
    id: 'act-1',
    title: 'Started CAP Theorem (Beginner)',
    detail: 'Completed What, Why, and How sections',
    time: '2 hours ago',
    type: 'lesson' as const,
  },
  {
    id: 'act-2',
    title: 'Practiced CAP Partition Simulation',
    detail: 'Tested CP reject vs AP stale read behavior',
    time: 'Yesterday',
    type: 'simulation' as const,
  },
  {
    id: 'act-3',
    title: 'Completed Git Reset vs Git Revert',
    detail: 'Marked as mastered (sample progress)',
    time: '3 days ago',
    type: 'milestone' as const,
  },
];

export const ACTIVE_ROADMAPS = [
  {
    id: 'rm-1',
    trackId: 'OVR-2D12851E904B8193',
    title: 'Distributed Systems Mastery',
    description: 'Consistency, replication, partitioning, and resilient backend architecture.',
    progressPercent: 18,
    nextTopicId: 'OVR-4825AC2CCDC0A06E',
    nextTopicTitle: 'CAP Theorem',
    accent: 'lavender' as const,
  },
  {
    id: 'rm-2',
    trackId: 'OVR-CA5B34BF81510C51',
    title: 'Engineering Foundations',
    description: 'Version control hygiene, C# fundamentals, and core software craft.',
    progressPercent: 42,
    nextTopicId: 'OVR-0B63F54EC5998095',
    nextTopicTitle: 'Git Merge vs Git Rebase',
    accent: 'peach' as const,
  },
];

export const MOCK_ACHIEVEMENTS = [
  {
    id: 'ach-1',
    title: 'First Partition',
    description: 'Ran the CAP partition simulation for the first time.',
    earned: true,
    accent: 'lavender' as const,
  },
  {
    id: 'ach-2',
    title: '7-Day Discipline',
    description: 'Maintained a daily learning streak for 7 consecutive days.',
    earned: true,
    accent: 'peach' as const,
  },
  {
    id: 'ach-3',
    title: 'Assessment Ready',
    description: 'Score 80%+ on a topic assessment.',
    earned: false,
    accent: 'lavender' as const,
  },
  {
    id: 'ach-4',
    title: 'Track Finisher',
    description: 'Complete every topic in a learning track.',
    earned: false,
    accent: 'peach' as const,
  },
];

export const MOCK_ASSESSMENT_HISTORY = [
  {
    id: 'ah-1',
    topicTitle: 'CAP Theorem',
    level: 'beginner',
    scorePercent: 67,
    passPercent: 80,
    passed: false,
    date: 'Sample run',
  },
  {
    id: 'ah-2',
    topicTitle: 'Git Merge vs Git Rebase',
    level: 'beginner',
    scorePercent: 100,
    passPercent: 80,
    passed: true,
    date: 'Sample run',
  },
];

export const MOCK_IMPORT_HISTORY = [
  {
    id: 'imp-1',
    topicId: 'OVR-4825AC2CCDC0A06E',
    title: 'CAP Theorem',
    revision: 1,
    status: 'Published' as const,
    importedAt: 'Pilot seed (mock)',
  },
  {
    id: 'imp-2',
    topicId: 'OVR-0DF479B4EC1606A7',
    title: 'Distributed Systems Foundations',
    revision: 1,
    status: 'Draft' as const,
    importedAt: 'Pending review (mock)',
  },
];

export const MOCK_TOPIC_SUGGESTIONS = [
  {
    id: 'sug-1',
    title: 'PACELC Theorem Deep Dive',
    track: 'Distributed systems and cloud',
    votes: 14,
    status: 'Under Review' as const,
  },
  {
    id: 'sug-2',
    title: 'Idempotency Keys in Distributed APIs',
    track: 'Web and application development',
    votes: 22,
    status: 'Planned' as const,
  },
];
