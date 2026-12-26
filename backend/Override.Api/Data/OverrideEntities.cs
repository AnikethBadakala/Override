using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class AppRoles
{
    public const string Learner = "Learner";
    public const string Admin = "Admin";
}

public static class CatalogNodeTypes
{
    public const string Root = "Root";
    public const string Track = "Track";
    public const string Module = "Module";
    public const string Topic = "Topic";
    public const string Subtopic = "Subtopic";
    public const string SourceRecord = "Source record";
}

public static class LessonStatuses
{
    public const string Draft = "Draft";
    public const string Published = "Published";
}

public static class TopicProgressStatuses
{
    public const string NotStarted = "NotStarted";
    public const string InProgress = "InProgress";
    public const string Completed = "Completed";
}

public static class SuggestionStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Implemented = "Implemented";
}

public static class ImportTypes
{
    public const string Catalog = "Catalog";
    public const string Lesson = "Lesson";
}

public static class ImportStatuses
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string NoOp = "NoOp";
    public const string Conflict = "Conflict";
}

public static class TopicScopes
{
    public const string Focused = "focused";
    public const string Comprehensive = "comprehensive";
    public const string Hybrid = "hybrid";
}

public interface IHasTimestamps
{
    DateTimeOffset CreatedAtUtc { get; set; }
    DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Identity & Sessions (Access ID Auth)
// =========================================================

public sealed class UserProfile : IHasTimestamps
{
    /// <summary>Internal application UUID (independent of any external auth provider).</summary>
    public Guid Id { get; set; }

    [MaxLength(120)]
    public string DisplayName { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? AvatarUrl { get; set; }

    [MaxLength(500)]
    public string? Bio { get; set; }

    /// <summary>Server-controlled role: Learner (default) or Admin.</summary>
    [MaxLength(32)]
    public string Role { get; set; } = AppRoles.Learner;

    /// <summary>HMAC-SHA256 hex digest of normalized Access ID using Auth:AccessIdHmacKey. Plaintext Access IDs are never stored.</summary>
    [MaxLength(128)]
    public string AccessIdHash { get; set; } = string.Empty;

    /// <summary>Deactivated accounts cannot sign in and all active sessions are revoked.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset? LastLoginAtUtc { get; set; }

    public ICollection<UserSession> Sessions { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    /// <summary>SHA-256 hex digest of the opaque 256-bit session cookie token.</summary>
    [MaxLength(128)]
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset LastSeenAtUtc { get; set; }
}

// =========================================================
// Knowledge Library (V11 Catalog + Lessons + Assets)
// =========================================================

public sealed class CatalogNode : IHasTimestamps
{
    /// <summary>Original V11 OVR identifier (e.g. OVR-4825AC2CCDC0A06E).</summary>
    [MaxLength(32)]
    public string Id { get; set; } = string.Empty;

    [MaxLength(32)]
    public string? ParentId { get; set; }
    public CatalogNode? Parent { get; set; }
    public ICollection<CatalogNode> Children { get; set; } = [];

    [MaxLength(32)]
    public string NodeType { get; set; } = string.Empty;

    [MaxLength(500)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? LearningTrack { get; set; }

    [MaxLength(300)]
    public string? ModuleName { get; set; }

    [MaxLength(64)]
    public string Sequence { get; set; } = string.Empty;

    public int? GlobalModuleOrder { get; set; }

    [MaxLength(200)]
    public string? ReviewStatus { get; set; }

    [MaxLength(64)]
    public string? SourceRow { get; set; }

    [MaxLength(200)]
    public string? Category { get; set; }

    [MaxLength(200)]
    public string? Subject { get; set; }

    [MaxLength(300)]
    public string? TopicName { get; set; }

    [MaxLength(500)]
    public string? SubtopicName { get; set; }

    public string? LearningObjectives { get; set; }

    [MaxLength(64)]
    public string? DifficultyLabel { get; set; }

    public string? SourceResource { get; set; }

    [MaxLength(100)]
    public string? ExistingTopicId { get; set; }

    /// <summary>False for Source record nodes so they are never treated as learnable topics.</summary>
    public bool IsLearnable { get; set; }

    /// <summary>True for categories, collections, and topics explicitly active in the Knowledge Library.</summary>
    public bool IsActiveLibrary { get; set; }

    /// <summary>True when archived (soft-hidden from learners while preserving historical records).</summary>
    public bool IsArchived { get; set; }

    /// <summary>True when authored content and revisions have been deleted while preserving topic identity and learner history.</summary>
    public bool IsContentDeleted { get; set; }

    public DateTimeOffset? ContentDeletedAtUtc { get; set; }

    /// <summary>True for nodes imported from legacy Master Catalog V11.</summary>
    public bool IsLegacy { get; set; }

    /// <summary>Human-readable description for categories, collections, and independent topics.</summary>
    public string? Description { get; set; }

    /// <summary>Explicit ordering within parent category/collection or root library.</summary>
    public int DisplayOrder { get; set; }

    /// <summary>JSON array of string tags for independent topics (PostgreSQL jsonb).</summary>
    public string? TagsJson { get; set; }

    /// <summary>Resolved owning Category (Track) node ID for fast filtering, including topics directly in a category.</summary>
    [MaxLength(32)]
    public string? CategoryId { get; set; }

    /// <summary>Optional topic scope classification: focused, comprehensive, or hybrid. Never auto-assigned for existing topics.</summary>
    [MaxLength(32)]
    public string? TopicScope { get; set; }

    public ICollection<CatalogPrerequisite> Prerequisites { get; set; } = [];
    public ICollection<CatalogPrerequisite> DependentNodes { get; set; } = [];
    public ICollection<Lesson> Lessons { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class CatalogPrerequisite
{
    [MaxLength(32)]
    public string NodeId { get; set; } = string.Empty;
    public CatalogNode Node { get; set; } = null!;

    [MaxLength(32)]
    public string PrerequisiteNodeId { get; set; } = string.Empty;
    public CatalogNode PrerequisiteNode { get; set; } = null!;
}

public sealed class Lesson : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    public int Revision { get; set; } = 1;

    [MaxLength(300)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(16)]
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>Server-owned status: Draft or Published.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = LessonStatuses.Draft;

    /// <summary>True only for the single active published revision of a topic.</summary>
    public bool IsActivePublished { get; set; }

    /// <summary>True when superseded educational content payload has been purged, retaining metadata only.</summary>
    public bool PayloadPurged { get; set; }

    public DateTimeOffset? PayloadPurgedAtUtc { get; set; }

    /// <summary>Standardized Content Schema V1.0 JSON document stored as PostgreSQL jsonb.</summary>
    public string DocumentJson { get; set; } = "{}";

    /// <summary>SHA-256 hex digest of normalized document JSON for idempotent reimport detection.</summary>
    [MaxLength(64)]
    public string ContentHash { get; set; } = string.Empty;

    public Guid? PublishedByUserId { get; set; }
    public UserProfile? PublishedByUser { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }

    public ICollection<LessonAsset> Assets { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class LessonAsset : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid? LessonId { get; set; }
    public Lesson? Lesson { get; set; }

    [MaxLength(200)]
    public string AssetKey { get; set; } = string.Empty;

    [MaxLength(255)]
    public string FileName { get; set; } = string.Empty;

    [MaxLength(120)]
    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    [MaxLength(500)]
    public string StoragePath { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Learning Roadmaps
// =========================================================

public sealed class Roadmap : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(120)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    public bool IsPublished { get; set; }

    public ICollection<RoadmapTopic> Topics { get; set; } = [];
    public ICollection<UserRoadmap> Enrollments { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class RoadmapTopic
{
    public Guid Id { get; set; }

    public Guid RoadmapId { get; set; }
    public Roadmap Roadmap { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    public int SortOrder { get; set; }
    public bool IsRequired { get; set; } = true;
}

public sealed class UserRoadmap : IHasTimestamps
{
    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    public Guid RoadmapId { get; set; }
    public Roadmap Roadmap { get; set; } = null!;

    public DateTimeOffset EnrolledAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Learning Progress
// =========================================================

public sealed class UserTopicProgress : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    [MaxLength(32)]
    public string DifficultyLevel { get; set; } = string.Empty;

    public int LessonRevision { get; set; } = 1;

    [MaxLength(32)]
    public string Status { get; set; } = TopicProgressStatuses.NotStarted;

    public bool NeedsRevision { get; set; }
    public DateTimeOffset? LastCompletedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class UserSectionProgress : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    [MaxLength(32)]
    public string DifficultyLevel { get; set; } = string.Empty;

    public int LessonRevision { get; set; } = 1;

    [MaxLength(120)]
    public string SectionId { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class AssessmentAttempt
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    public Guid? LessonId { get; set; }
    public Lesson? Lesson { get; set; }

    /// <summary>Snapshot of the lesson title preserved if topic content/revisions are later deleted.</summary>
    [MaxLength(300)]
    public string? HistoricalLessonTitle { get; set; }

    [MaxLength(32)]
    public string DifficultyLevel { get; set; } = string.Empty;

    public int LessonRevision { get; set; } = 1;
    public int ScorePercent { get; set; }
    public int PassPercent { get; set; }
    public bool Passed { get; set; }
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }

    public string AnswersJson { get; set; } = "{}";

    public DateTimeOffset SubmittedAtUtc { get; set; }
}

public sealed class RevisionSchedule : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    [MaxLength(32)]
    public string DifficultyLevel { get; set; } = string.Empty;

    public int LessonRevision { get; set; } = 1;

    public DateTimeOffset DueAtUtc { get; set; }
    public int IntervalDays { get; set; } = 1;
    public double EaseFactor { get; set; } = 2.5;
    public int RepetitionCount { get; set; }

    [MaxLength(64)]
    public string Reason { get; set; } = "SpacedRepetition";

    public DateTimeOffset? LastReviewedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Personal Learning
// =========================================================

public sealed class Bookmark
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    /// <summary>Bookmark granularity: topic, difficulty, or section.</summary>
    [MaxLength(24)]
    public string BookmarkType { get; set; } = BookmarkTypes.Topic;

    [MaxLength(32)]
    public string? DifficultyLevel { get; set; }

    [MaxLength(120)]
    public string? SectionId { get; set; }

    /// <summary>Snapshot of the section title when bookmarked (used if a revision later removes the section).</summary>
    [MaxLength(500)]
    public string? SectionTitle { get; set; }

    /// <summary>Snapshot of the hierarchy path (e.g. "Loading Strategies → Lazy Loading") when bookmarked.</summary>
    [MaxLength(1000)]
    public string? HierarchyPath { get; set; }

    /// <summary>Lesson revision active at the time the bookmark was created.</summary>
    public int? LessonRevision { get; set; }

    /// <summary>Normalized uniqueness key per user and topic: "topic", "difficulty:{level}", or "section:{level}:{sectionId}".</summary>
    [MaxLength(200)]
    public string TargetKey { get; set; } = "topic";

    public DateTimeOffset CreatedAtUtc { get; set; }
}

public static class BookmarkTypes
{
    public const string Topic = "topic";
    public const string Difficulty = "difficulty";
    public const string Section = "section";
}

public sealed class PersonalNote : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    [MaxLength(120)]
    public string? SectionId { get; set; }

    public string Content { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class TopicSuggestion : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? SuggestedTrack { get; set; }

    [MaxLength(32)]
    public string Status { get; set; } = SuggestionStatuses.Pending;

    [MaxLength(1000)]
    public string? AdminNotes { get; set; }

    public Guid? ReviewedByUserId { get; set; }
    public UserProfile? ReviewedByUser { get; set; }
    public DateTimeOffset? ReviewedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Gamification
// =========================================================

public sealed class UserActivity
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    public DateOnly ActivityDate { get; set; }

    [MaxLength(64)]
    public string ActivityType { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? ReferenceId { get; set; }

    public int MinutesSpent { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }
}

public sealed class UserXpTransaction
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    public int Amount { get; set; }

    [MaxLength(120)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>Unique idempotency key to prevent duplicate XP awards.</summary>
    [MaxLength(200)]
    public string IdempotencyKey { get; set; } = string.Empty;

    [MaxLength(120)]
    public string? ReferenceId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

// =========================================================
// Administration
// =========================================================

public sealed class ImportHistory
{
    public Guid Id { get; set; }

    [MaxLength(32)]
    public string ImportType { get; set; } = string.Empty;

    [MaxLength(300)]
    public string SourceName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? ContentHash { get; set; }

    public Guid? ImportedByUserId { get; set; }
    public UserProfile? ImportedByUser { get; set; }

    [MaxLength(32)]
    public string Status { get; set; } = string.Empty;

    public int RecordsProcessed { get; set; }
    public int RecordsFailed { get; set; }

    public string? ErrorDetailsJson { get; set; }

    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}

// =========================================================
// Full-Content Search Index
// =========================================================

public static class SearchEntryTypes
{
    public const string Topic = "topic";
    public const string Section = "section";
}

public sealed class LessonSearchEntry
{
    public Guid Id { get; set; }

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    public Guid LessonId { get; set; }
    public Lesson Lesson { get; set; } = null!;

    public int LessonRevision { get; set; }

    /// <summary>Entry granularity: topic or section.</summary>
    [MaxLength(24)]
    public string EntryType { get; set; } = SearchEntryTypes.Section;

    [MaxLength(32)]
    public string? DifficultyLevel { get; set; }

    [MaxLength(120)]
    public string? SectionId { get; set; }

    [MaxLength(64)]
    public string? SectionKind { get; set; }

    [MaxLength(500)]
    public string? SectionTitle { get; set; }

    /// <summary>Display hierarchy path (e.g. "Loading Strategies → Lazy Loading") for hierarchical topics.</summary>
    [MaxLength(1000)]
    public string? HierarchyPath { get; set; }

    [MaxLength(500)]
    public string TopicTitle { get; set; } = string.Empty;

    public string? TopicDescription { get; set; }

    [MaxLength(32)]
    public string? CategoryId { get; set; }

    [MaxLength(200)]
    public string? CategoryName { get; set; }

    [MaxLength(32)]
    public string? CollectionId { get; set; }

    [MaxLength(300)]
    public string? CollectionName { get; set; }

    public string? TagsText { get; set; }

    public string? ObjectivesText { get; set; }

    /// <summary>Plain text extracted from searchable lesson content (never includes assessment answer keys or personal notes).</summary>
    public string BodyText { get; set; } = string.Empty;

    public int SearchOrder { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }
}

// =========================================================
// Administrative Audit Log
// =========================================================

public sealed class AdminAuditLog
{
    public Guid Id { get; set; }

    public Guid? AdminUserId { get; set; }
    public UserProfile? AdminUser { get; set; }

    [MaxLength(64)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(32)]
    public string TargetType { get; set; } = string.Empty;

    [MaxLength(120)]
    public string TargetId { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? TargetTitle { get; set; }

    public int? Revision { get; set; }

    [MaxLength(32)]
    public string Result { get; set; } = "Succeeded";

    [MaxLength(1000)]
    public string? Reason { get; set; }

    public string? MetadataJson { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}

// =========================================================
// Active Learning Engagement Tracking (Aggregated Daily)
// =========================================================

public sealed class LearningEngagementDaily
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    public DateOnly EngagementDate { get; set; }

    [MaxLength(32)]
    public string TopicId { get; set; } = string.Empty;
    public CatalogNode Topic { get; set; } = null!;

    [MaxLength(32)]
    public string DifficultyLevel { get; set; } = string.Empty;

    public int LessonRevision { get; set; }

    [MaxLength(120)]
    public string SectionId { get; set; } = string.Empty;

    public int ActiveSeconds { get; set; }

    public int HeartbeatCount { get; set; }

    public DateTimeOffset FirstRecordedAtUtc { get; set; }
    public DateTimeOffset LastRecordedAtUtc { get; set; }
}

public sealed class LearningHeartbeatState
{
    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(64)]
    public string LastClientSessionId { get; set; } = string.Empty;

    public long LastSequence { get; set; }

    [MaxLength(32)]
    public string LastTopicId { get; set; } = string.Empty;

    [MaxLength(32)]
    public string LastDifficultyLevel { get; set; } = string.Empty;

    public int LastLessonRevision { get; set; }

    [MaxLength(120)]
    public string LastSectionId { get; set; } = string.Empty;

    [MaxLength(160)]
    public string LastIdempotencyKey { get; set; } = string.Empty;

    public DateTimeOffset LastHeartbeatAtUtc { get; set; }
}
