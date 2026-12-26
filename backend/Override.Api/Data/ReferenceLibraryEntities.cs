using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class ReferenceDocumentStatuses
{
    public const string Draft = "Draft";
    public const string Published = "Published";
    public const string Unpublished = "Unpublished";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Draft,
        Published,
        Unpublished
    };
}

/// <summary>
/// Category for organizing uploaded Reference Library Markdown documents.
/// Completely independent of Knowledge Library and AI Project Lab categories.
/// </summary>
public sealed class ReferenceCategory : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(140)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public int DisplayOrder { get; set; }

    public ICollection<ReferenceDocument> Documents { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// Read-only shared Markdown reference document uploaded by an administrator.
/// Preserves the original uploaded Markdown verbatim without AI rewriting or restructuring.
/// Ownership user foreign keys use SetNull so deleting an admin never deletes shared references.
/// </summary>
public sealed class ReferenceDocument : IHasTimestamps
{
    public Guid Id { get; set; }

    [MaxLength(250)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(280)]
    public string Slug { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    public Guid CategoryId { get; set; }
    public ReferenceCategory Category { get; set; } = null!;

    /// <summary>JSON array of tag strings stored as jsonb.</summary>
    public string TagsJson { get; set; } = "[]";

    /// <summary>Draft, Published, or Unpublished.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = ReferenceDocumentStatuses.Draft;

    /// <summary>Original uploaded Markdown content preserved verbatim.</summary>
    public string MarkdownContent { get; set; } = string.Empty;

    public int ContentLengthBytes { get; set; }

    [MaxLength(64)]
    public string ContentHash { get; set; } = string.Empty;

    [MaxLength(255)]
    public string? SourceFileName { get; set; }

    public Guid? UploadedByUserId { get; set; }
    public UserProfile? UploadedByUser { get; set; }

    public Guid? UpdatedByUserId { get; set; }
    public UserProfile? UpdatedByUser { get; set; }

    public Guid? PublishedByUserId { get; set; }
    public UserProfile? PublishedByUser { get; set; }

    public DateTimeOffset? PublishedAtUtc { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
