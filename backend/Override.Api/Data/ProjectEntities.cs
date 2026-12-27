using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class ProjectStatuses
{
    public const string Draft = "Draft";
    public const string Published = "Published";
}

public static class ProjectDifficulties
{
    public const string Beginner = "beginner";
    public const string Intermediate = "intermediate";
    public const string Advanced = "advanced";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Beginner,
        Intermediate,
        Advanced
    };
}

public static class ProjectLanguages
{
    public const string DotNet = "dotnet";
    public const string Python = "python";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        DotNet,
        Python
    };
}

public static class ProjectPackageKinds
{
    public const string Source = "source";
    public const string Resource = "resource";
    public const string SourceMarkdown = "source_markdown";
}

// =========================================================
// AI Project Lab — Independent Module Entities
// =========================================================

public sealed class ProjectCategory : IHasTimestamps
{
    [MaxLength(32)]
    public string Id { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(200)]
    public string Slug { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int DisplayOrder { get; set; }

    public bool IsArchived { get; set; }

    public ICollection<Project> Projects { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class Project : IHasTimestamps
{
    [MaxLength(32)]
    public string Id { get; set; } = string.Empty;

    [MaxLength(32)]
    public string CategoryId { get; set; } = string.Empty;
    public ProjectCategory Category { get; set; } = null!;

    [MaxLength(300)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(300)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string ShortDescription { get; set; } = string.Empty;

    /// <summary>Single project difficulty: beginner, intermediate, or advanced.</summary>
    [MaxLength(32)]
    public string Difficulty { get; set; } = ProjectDifficulties.Beginner;

    public int EstimatedHours { get; set; }

    /// <summary>JSON array of string tags (PostgreSQL jsonb).</summary>
    public string? TagsJson { get; set; }

    /// <summary>JSON array of primary technologies (PostgreSQL jsonb).</summary>
    public string? TechnologiesJson { get; set; }

    public bool HasZeroCostPath { get; set; } = true;

    public int DisplayOrder { get; set; }

    public bool IsArchived { get; set; }

    /// <summary>True when authored content, revisions, and packages have been deleted while preserving historical learner records.</summary>
    public bool IsContentDeleted { get; set; }

    public DateTimeOffset? ContentDeletedAtUtc { get; set; }

    public ICollection<ProjectRevision> Revisions { get; set; } = [];
    public ICollection<ProjectPackage> Packages { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class ProjectRevision : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(32)]
    public string ProjectId { get; set; } = string.Empty;
    public Project Project { get; set; } = null!;

    public int Revision { get; set; } = 1;

    [MaxLength(300)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(16)]
    public string SchemaVersion { get; set; } = "1.0";

    /// <summary>Server-owned status: Draft or Published.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = ProjectStatuses.Draft;

    /// <summary>True only for the single active published revision of a project.</summary>
    public bool IsActivePublished { get; set; }

    /// <summary>True when superseded project JSON and unreferenced packages/blobs have been purged, retaining metadata only.</summary>
    public bool PayloadPurged { get; set; }

    public DateTimeOffset? PayloadPurgedAtUtc { get; set; }

    /// <summary>AI Project Lab Schema V1.0 JSON document stored as PostgreSQL jsonb.</summary>
    public string DocumentJson { get; set; } = "{}";

    /// <summary>SHA-256 hex digest of canonical document JSON.</summary>
    [MaxLength(64)]
    public string ContentHash { get; set; } = string.Empty;

    public Guid? PublishedByUserId { get; set; }
    public UserProfile? PublishedByUser { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }

    public ICollection<ProjectPackage> Packages { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class ProjectPackage : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(32)]
    public string ProjectId { get; set; } = string.Empty;
    public Project Project { get; set; } = null!;

    public Guid ProjectRevisionId { get; set; }
    public ProjectRevision ProjectRevision { get; set; } = null!;

    /// <summary>source (implementation ZIP) or resource (supporting file).</summary>
    [MaxLength(32)]
    public string PackageKind { get; set; } = ProjectPackageKinds.Source;

    /// <summary>dotnet, python, or null for shared resources.</summary>
    [MaxLength(16)]
    public string? Language { get; set; }

    /// <summary>Logical resource key referenced in project JSON.</summary>
    [MaxLength(120)]
    public string? ResourceKey { get; set; }

    [MaxLength(255)]
    public string FileName { get; set; } = string.Empty;

    [MaxLength(120)]
    public string ContentType { get; set; } = "application/zip";

    public long SizeBytes { get; set; }

    [MaxLength(64)]
    public string Sha256Checksum { get; set; } = string.Empty;

    public int EntryCount { get; set; }

    public Guid? UploadedByUserId { get; set; }
    public UserProfile? UploadedByUser { get; set; }

    public ProjectPackageBlob? Blob { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class ProjectPackageBlob
{
    public Guid PackageId { get; set; }
    public ProjectPackage Package { get; set; } = null!;

    public byte[] ContentBytes { get; set; } = [];
}

public sealed class UserProjectEnrollment : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string ProjectId { get; set; } = string.Empty;
    public Project Project { get; set; } = null!;

    /// <summary>Selected implementation language: dotnet or python.</summary>
    [MaxLength(16)]
    public string SelectedLanguage { get; set; } = ProjectLanguages.DotNet;

    public int CurrentRevision { get; set; } = 1;

    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset LastAccessedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class UserProjectTaskProgress : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string ProjectId { get; set; } = string.Empty;
    public Project Project { get; set; } = null!;

    /// <summary>Implementation language this progress belongs to (dotnet or python).</summary>
    [MaxLength(16)]
    public string Language { get; set; } = ProjectLanguages.DotNet;

    public int ProjectRevision { get; set; } = 1;

    [MaxLength(120)]
    public string MilestoneId { get; set; } = string.Empty;

    [MaxLength(120)]
    public string TaskId { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }

    [MaxLength(300)]
    public string? HistoricalMilestoneTitle { get; set; }

    [MaxLength(300)]
    public string? HistoricalTaskTitle { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class ProjectBookmark
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public UserProfile User { get; set; } = null!;

    [MaxLength(32)]
    public string ProjectId { get; set; } = string.Empty;
    public Project Project { get; set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; set; }
}
