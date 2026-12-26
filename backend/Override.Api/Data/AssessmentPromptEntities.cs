using System.ComponentModel.DataAnnotations;

namespace Override.Api.Data;

public static class PromptRevisionStatuses
{
    public const string Draft = "Draft";
    public const string Published = "Published";
    public const string Archived = "Archived";
}

/// <summary>
/// Administrator-managed assessment prompt template identity (one per category).
/// Shared application content — never deleted when an administrator account is deleted or reset.
/// </summary>
public sealed class AssessmentPromptTemplate : IHasTimestamps
{
    public Guid Id { get; set; }

    /// <summary>mcq, code_snippets, or scenario_based (unique).</summary>
    [MaxLength(32)]
    public string Category { get; set; } = IndependentAssessmentCategories.Mcq;

    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    /// <summary>Single currently active published revision. Null when deactivated or unpublished.</summary>
    public Guid? ActiveRevisionId { get; set; }
    public AssessmentPromptRevision? ActiveRevision { get; set; }

    public bool IsActive { get; set; } = true;

    public Guid? UpdatedByUserId { get; set; }
    public UserProfile? UpdatedByUser { get; set; }

    public ICollection<AssessmentPromptRevision> Revisions { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>
/// Immutable revision of an assessment prompt template for versioning and rollback.
/// </summary>
public sealed class AssessmentPromptRevision : IHasTimestamps
{
    public Guid Id { get; set; }

    public Guid TemplateId { get; set; }
    public AssessmentPromptTemplate Template { get; set; } = null!;

    public int RevisionNumber { get; set; } = 1;

    /// <summary>Raw plain-text prompt template with documented placeholders.</summary>
    public string TemplateContent { get; set; } = string.Empty;

    /// <summary>Draft, Published, or Archived.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = PromptRevisionStatuses.Draft;

    [MaxLength(500)]
    public string? ChangeSummary { get; set; }

    public DateTimeOffset? PublishedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public UserProfile? CreatedByUser { get; set; }

    public Guid? PublishedByUserId { get; set; }
    public UserProfile? PublishedByUser { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
