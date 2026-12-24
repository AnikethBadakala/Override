import type { CatalogTopic, CatalogTrack } from '../types/catalog';

/**
 * Representative sample of OVERRIDE_Learning_Catalog_V11.csv (Track > Module > Topic > Subtopic).
 * Real Node_IDs and Hierarchy preserved verbatim; Source record rows are intentionally excluded.
 * Full catalog totals in V11: 8 Tracks, 75 Modules, 1,473 Topics, 7,127 Subtopics.
 */
export const CATALOG_STATS = {
  tracks: 8,
  modules: 75,
  topics: 1473,
  subtopics: 7127,
  sourceRecordsExcluded: 7164,
  availableLessons: 1,
};

export const MOCK_CATALOG_TRACKS: CatalogTrack[] = [
  {
    nodeId: 'OVR-2D12851E904B8193',
    sequence: '05',
    name: 'Distributed systems and cloud',
    description:
      'Design resilient, scalable distributed architectures covering consistency, partitioning, caching, and load balancing.',
    accent: 'lavender',
    topicCountLabel: 'Pilot lesson available',
    modules: [
      {
        nodeId: 'OVR-2843F55156D2A0AE',
        parentId: 'OVR-2D12851E904B8193',
        sequence: '05.04',
        globalOrder: 39,
        name: 'Distributed consistency and data',
        topics: [
          {
            nodeId: 'OVR-4825AC2CCDC0A06E',
            parentId: 'OVR-2843F55156D2A0AE',
            trackId: 'OVR-2D12851E904B8193',
            moduleId: 'OVR-2843F55156D2A0AE',
            sequence: '05.04.003',
            name: 'CAP Theorem',
            description:
              'Understand linearizability, availability, network partitions, CP vs AP trade-offs, and practical system choices.',
            difficulty: ['beginner', 'intermediate', 'advanced'],
            availability: 'Available',
            progress: 'In Progress',
            estimatedMinutes: 60,
            prerequisiteIds: [],
            hasLesson: true,
            subtopics: [
              {
                nodeId: 'OVR-B27DABA4952FAFD5',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.004',
                name: 'Why CAP exists',
                coveredByPilot: true,
              },
              {
                nodeId: 'OVR-C657FE6BFD6F7BBF',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.005',
                name: 'What C, A, and P actually mean',
                coveredByPilot: true,
              },
              {
                nodeId: 'OVR-9859A68D075AAED8',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.006',
                name: 'Why network partitions are unavoidable',
              },
              {
                nodeId: 'OVR-51C3F888040C03B4',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.008',
                name: 'CP vs AP systems',
                coveredByPilot: true,
              },
              {
                nodeId: 'OVR-34379E9064158FEA',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.009',
                name: 'Why "CA system" is misleading',
                coveredByPilot: true,
              },
              {
                nodeId: 'OVR-F46CB2162CB32381',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.011',
                name: 'Replication and quorum connection',
              },
              {
                nodeId: 'OVR-F6365B016EB057B6',
                parentId: 'OVR-4825AC2CCDC0A06E',
                sequence: '05.04.003.012',
                name: 'CAP vs database transactions/ACID',
              },
            ],
          },
          {
            nodeId: 'OVR-0DF479B4EC1606A7',
            parentId: 'OVR-2843F55156D2A0AE',
            trackId: 'OVR-2D12851E904B8193',
            moduleId: 'OVR-2843F55156D2A0AE',
            sequence: '05.04.001',
            name: 'Distributed Systems Foundations',
            description:
              'Core concepts of distributed storage, consensus, failure modes, and reasoning about partial failures.',
            difficulty: ['beginner', 'intermediate'],
            availability: 'Coming Soon',
            progress: 'Not Started',
            estimatedMinutes: 45,
            prerequisiteIds: [],
            subtopics: [
              {
                nodeId: 'OVR-8A30D4D3434B89F4',
                parentId: 'OVR-0DF479B4EC1606A7',
                sequence: '05.04.001.003',
                name: 'CAP theorem: explain it accurately and practically.',
              },
            ],
          },
        ],
      },
      {
        nodeId: 'OVR-9E95DE08305A1AAB',
        parentId: 'OVR-2D12851E904B8193',
        sequence: '05.01',
        globalOrder: 36,
        name: 'System design foundations',
        topics: [
          {
            nodeId: 'OVR-DEMO-0501001',
            parentId: 'OVR-9E95DE08305A1AAB',
            trackId: 'OVR-2D12851E904B8193',
            moduleId: 'OVR-9E95DE08305A1AAB',
            sequence: '05.01.001',
            name: 'Requirements & Capacity Estimation',
            description:
              'Translate functional and non-functional requirements into latency, throughput, and storage estimates.',
            difficulty: ['beginner', 'intermediate'],
            availability: 'Coming Soon',
            progress: 'Not Started',
            estimatedMinutes: 35,
            prerequisiteIds: [],
            subtopics: [],
          },
        ],
      },
    ],
  },
  {
    nodeId: 'OVR-CA5B34BF81510C51',
    sequence: '01',
    name: 'Engineering foundations',
    description:
      'Master Git workflows, C# language fundamentals, object orientation, concurrency, and memory performance.',
    accent: 'peach',
    topicCountLabel: 'Core track',
    modules: [
      {
        nodeId: 'OVR-45891BDBB4462D11',
        parentId: 'OVR-CA5B34BF81510C51',
        sequence: '01.01',
        globalOrder: 1,
        name: 'Git and version control',
        topics: [
          {
            nodeId: 'OVR-0B63F54EC5998095',
            parentId: 'OVR-45891BDBB4462D11',
            trackId: 'OVR-CA5B34BF81510C51',
            moduleId: 'OVR-45891BDBB4462D11',
            sequence: '01.01.001',
            name: 'Git Merge vs Git Rebase',
            description:
              'Compare branch history preservation against linear history rewriting for clean team collaboration.',
            difficulty: ['beginner'],
            availability: 'Coming Soon',
            progress: 'Completed',
            estimatedMinutes: 25,
            prerequisiteIds: [],
            subtopics: [
              {
                nodeId: 'OVR-A97FECBEA45792F2',
                parentId: 'OVR-0B63F54EC5998095',
                sequence: '01.01.001.001',
                name: 'git merge',
              },
              {
                nodeId: 'OVR-737EEE84C38BFBBE',
                parentId: 'OVR-0B63F54EC5998095',
                sequence: '01.01.001.002',
                name: 'git rebase',
              },
              {
                nodeId: 'OVR-B69E80C77FCA7830',
                parentId: 'OVR-0B63F54EC5998095',
                sequence: '01.01.001.003',
                name: 'Branch history preservation',
              },
              {
                nodeId: 'OVR-95B688B3D1DC73D1',
                parentId: 'OVR-0B63F54EC5998095',
                sequence: '01.01.001.004',
                name: 'Linear history',
              },
            ],
          },
          {
            nodeId: 'OVR-37703EC106AB1E32',
            parentId: 'OVR-45891BDBB4462D11',
            trackId: 'OVR-CA5B34BF81510C51',
            moduleId: 'OVR-45891BDBB4462D11',
            sequence: '01.01.002',
            name: 'Git Reset vs Git Revert',
            description:
              'Know when to undo local commits safely versus creating inverse commits on shared branches.',
            difficulty: ['beginner'],
            availability: 'Coming Soon',
            progress: 'Completed',
            estimatedMinutes: 20,
            prerequisiteIds: ['OVR-0B63F54EC5998095'],
            subtopics: [
              {
                nodeId: 'OVR-098A246807F13631',
                parentId: 'OVR-37703EC106AB1E32',
                sequence: '01.01.002.001',
                name: 'git reset',
              },
              {
                nodeId: 'OVR-6BB8C3016C472695',
                parentId: 'OVR-37703EC106AB1E32',
                sequence: '01.01.002.002',
                name: 'git revert',
              },
              {
                nodeId: 'OVR-802F676AAB643967',
                parentId: 'OVR-37703EC106AB1E32',
                sequence: '01.01.002.003',
                name: 'Local history rewriting',
              },
              {
                nodeId: 'OVR-CC40B365AF38BF76',
                parentId: 'OVR-37703EC106AB1E32',
                sequence: '01.01.002.004',
                name: 'Undo commit',
              },
            ],
          },
        ],
      },
      {
        nodeId: 'OVR-93563A9E311BEFAA',
        parentId: 'OVR-CA5B34BF81510C51',
        sequence: '01.05',
        globalOrder: 5,
        name: 'C# concurrency and async',
        topics: [
          {
            nodeId: 'OVR-A28FF4BB67B6A53C',
            parentId: 'OVR-93563A9E311BEFAA',
            trackId: 'OVR-CA5B34BF81510C51',
            moduleId: 'OVR-93563A9E311BEFAA',
            sequence: '01.05.001',
            name: 'Git Fetch vs Git Pull',
            description:
              'Representative catalog entry from V11 illustrating prerequisite and sequence navigation.',
            difficulty: ['beginner', 'intermediate'],
            availability: 'Coming Soon',
            progress: 'Not Started',
            estimatedMinutes: 15,
            prerequisiteIds: ['OVR-0B63F54EC5998095'],
            subtopics: [
              {
                nodeId: 'OVR-D7F7309F436FAA39',
                parentId: 'OVR-A28FF4BB67B6A53C',
                sequence: '01.01.003.001',
                name: 'git fetch',
              },
            ],
          },
        ],
      },
    ],
  },
  {
    nodeId: 'OVR-E177DB4390336DAD',
    sequence: '02',
    name: 'Web and application development',
    description:
      'Build modern ASP.NET Core APIs, React/TypeScript frontends, and resilient full-stack workflows.',
    accent: 'lavender',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
  {
    nodeId: 'OVR-57B7A483678FFDE6',
    sequence: '03',
    name: 'Data engineering',
    description: 'Relational modeling, PostgreSQL indexing, migrations, and analytical pipelines.',
    accent: 'peach',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
  {
    nodeId: 'OVR-3BE0953AEB11412A',
    sequence: '04',
    name: 'Algorithms and software design',
    description: 'Data structures, problem-solving patterns, SOLID design, and architectural trade-offs.',
    accent: 'lavender',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
  {
    nodeId: 'OVR-A2BE29B5398AE054',
    sequence: '06',
    name: 'Security and identity',
    description: 'Authentication, authorization, JWTs, OAuth, OWASP risks, and secure API design.',
    accent: 'peach',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
  {
    nodeId: 'OVR-2ADB93B7714C0612',
    sequence: '07',
    name: 'AI engineering',
    description: 'LLM integration patterns, evaluation, retrieval systems, and production guardrails.',
    accent: 'lavender',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
  {
    nodeId: 'OVR-806A9859006EC90A',
    sequence: '08',
    name: 'Career and reference',
    description: 'System design interviews, engineering leadership, communication, and career growth.',
    accent: 'peach',
    topicCountLabel: 'Catalog track',
    modules: [],
  },
];

export const ALL_SAMPLE_TOPICS: CatalogTopic[] = MOCK_CATALOG_TRACKS.flatMap((track) =>
  track.modules.flatMap((mod) => mod.topics),
);

export function findTopicById(topicId: string): CatalogTopic | undefined {
  return ALL_SAMPLE_TOPICS.find((t) => t.nodeId === topicId);
}
