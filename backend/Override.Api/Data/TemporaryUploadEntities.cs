namespace Override.Api.Data;

public static class TemporaryUploadStatuses
{
    public const string Authorized = "Authorized";
    public const string Validated = "Validated";
    public const string Imported = "Imported";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
    public const string CleanupPending = "CleanupPending";
    public const string Deleted = "Deleted";
}

public static class TemporaryUploadModules
{
    public const string KnowledgeLibrary = "knowledge-library";
}

/// <summary>
/// Tracks metadata for short-lived private Supabase Storage uploads.
/// Canonical learning content continues to live in PostgreSQL; temporary files are deleted
/// after successful import, cancellation, expiry, or abandonment.
/// </summary>
public sealed class TemporaryUpload : IHasTimestamps
{
    public Guid Id { get; set; }
    public string Module { get; set; } = TemporaryUploadModules.KnowledgeLibrary;
    public Guid UploadedByUserId { get; set; }
    public UserProfile UploadedByUser { get; set; } = null!;

    public string BucketName { get; set; } = "temporary-imports";
    public string ObjectPath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long ExpectedSizeBytes { get; set; }
    public long? ActualSizeBytes { get; set; }
    public string? ContentHash { get; set; }

    public string Mode { get; set; } = "create";
    public string? TargetTopicId { get; set; }

    public string Status { get; set; } = TemporaryUploadStatuses.Authorized;
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ValidatedAtUtc { get; set; }
    public DateTimeOffset? ImportedAtUtc { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }

    public int CleanupAttempts { get; set; }
    public DateTimeOffset? LastCleanupAttemptAtUtc { get; set; }
    public string? LastCleanupError { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
