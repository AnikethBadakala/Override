using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class ReferenceTypes
{
    public const string Markdown = "markdown";
    public const string Website = "website";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Markdown,
        Website
    };
}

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
/// Legacy category entity retained solely for non-destructive backward compatibility
/// with existing database rows. No longer required by Reference Library.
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
/// Shared reference item supporting two types:
/// 1) Markdown document (stored verbatim and sanitized at render time)
/// 2) External website link (HTTP/HTTPS URL only; never fetched or scraped)
/// Ownership user foreign keys use SetNull so deleting an account never deletes shared references.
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

    /// <summary>Reference type: "markdown" or "website".</summary>
    [MaxLength(32)]
    public string ReferenceType { get; set; } = ReferenceTypes.Markdown;

    /// <summary>Validated HTTP/HTTPS URL for website references. Null for Markdown references.</summary>
    [MaxLength(2048)]
    public string? ExternalUrl { get; set; }

    /// <summary>Legacy nullable category association retained without deleting existing documents.</summary>
    public Guid? CategoryId { get; set; }
    public ReferenceCategory? Category { get; set; }

    /// <summary>JSON array of tag strings stored as jsonb.</summary>
    public string TagsJson { get; set; } = "[]";

    /// <summary>New references are immediately Published.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = ReferenceDocumentStatuses.Published;

    /// <summary>Original uploaded Markdown content preserved verbatim (empty for website links).</summary>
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
