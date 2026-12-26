using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Assessments;
using Override.Api.Data;

namespace Override.Api.Prompts;

public sealed record PublishedPromptSummaryDto(
    string Category,
    string CategoryLabel,
    string Name,
    string? Description,
    bool IsAvailable,
    int? RevisionNumber,
    DateTimeOffset? UpdatedAtUtc);

public sealed record PublishedPromptDetailDto(
    string Category,
    string CategoryLabel,
    string Name,
    string? Description,
    int RevisionNumber,
    string TemplateContent,
    DateTimeOffset PublishedAtUtc,
    IReadOnlyList<string> Placeholders,
    int MaxQuestions);

public sealed record AdminPromptTemplateSummaryDto(
    Guid Id,
    string Category,
    string CategoryLabel,
    string Name,
    string? Description,
    bool IsActive,
    string PublicationStatus,
    int? ActiveRevisionNumber,
    int LatestRevisionNumber,
    int RevisionCount,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminPromptRevisionDto(
    Guid Id,
    int RevisionNumber,
    string Status,
    string? ChangeSummary,
    string TemplateContent,
    bool IsActivePublished,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminPromptTemplateDetailDto(
    Guid Id,
    string Category,
    string CategoryLabel,
    string Name,
    string? Description,
    bool IsActive,
    Guid? ActiveRevisionId,
    int? ActiveRevisionNumber,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<string> RequiredPlaceholders,
    IReadOnlyList<AdminPromptRevisionDto> Revisions);

public sealed record PromptPreviewSampleInput(
    string? Subject,
    string? Difficulty,
    string? ExperienceYears,
    int? QuestionCount,
    string? ProgrammingLanguage,
    string? FocusAreas);

public static class AssessmentPromptService
{
    private static readonly string[] OrderedCategories =
    [
        IndependentAssessmentCategories.Mcq,
        IndependentAssessmentCategories.CodeSnippets,
        IndependentAssessmentCategories.ScenarioBased
    ];

    /// <summary>
    /// Idempotently ensures all three default assessment prompt templates exist with Revision 1 published.
    /// </summary>
    public static async Task EnsureDefaultTemplatesAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var existingCategories = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Select(t => t.Category)
            .ToListAsync(cancellationToken);

        var existingSet = new HashSet<string>(existingCategories, StringComparer.OrdinalIgnoreCase);
        var added = false;
        var now = DateTimeOffset.UtcNow;

        foreach (var category in OrderedCategories)
        {
            if (existingSet.Contains(category)) continue;

            var templateId = Guid.NewGuid();
            var revisionId = Guid.NewGuid();
            var content = AssessmentPromptDefaults.GetDefaultTemplate(category);

            var template = new AssessmentPromptTemplate
            {
                Id = templateId,
                Category = category,
                Name = AssessmentPromptDefaults.GetDefaultName(category),
                Description = AssessmentPromptDefaults.GetDefaultDescription(category),
                IsActive = true,
                ActiveRevisionId = null,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            var revision = new AssessmentPromptRevision
            {
                Id = revisionId,
                TemplateId = templateId,
                RevisionNumber = 1,
                TemplateContent = content,
                Status = PromptRevisionStatuses.Published,
                ChangeSummary = "Initial default OVERRIDE Assessment Schema V1.0 template.",
                PublishedAtUtc = now,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.AssessmentPromptTemplates.Add(template);
            dbContext.AssessmentPromptRevisions.Add(revision);
            await dbContext.SaveChangesAsync(cancellationToken);

            template.ActiveRevisionId = revisionId;
            await dbContext.SaveChangesAsync(cancellationToken);
            added = true;
        }

        if (added)
        {
            // Keep tracker clean for subsequent reads
            dbContext.ChangeTracker.Clear();
        }
    }

    public static async Task<IReadOnlyList<PublishedPromptSummaryDto>> GetPublishedSummariesAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplatesAsync(dbContext, cancellationToken);

        var templates = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .ToListAsync(cancellationToken);

        var map = templates.ToDictionary(t => t.Category, StringComparer.OrdinalIgnoreCase);
        return OrderedCategories.Select(cat =>
        {
            if (!map.TryGetValue(cat, out var t))
            {
                return new PublishedPromptSummaryDto(
                    cat, IndependentAssessmentCategories.DisplayLabel(cat),
                    AssessmentPromptDefaults.GetDefaultName(cat),
                    AssessmentPromptDefaults.GetDefaultDescription(cat),
                    false, null, null);
            }

            var available = t.IsActive && t.ActiveRevision is not null &&
                            t.ActiveRevision.Status == PromptRevisionStatuses.Published;
            return new PublishedPromptSummaryDto(
                cat,
                IndependentAssessmentCategories.DisplayLabel(cat),
                t.Name,
                t.Description,
                available,
                available ? t.ActiveRevision?.RevisionNumber : null,
                t.UpdatedAtUtc);
        }).ToList();
    }

    public static async Task<PublishedPromptDetailDto?> GetPublishedByCategoryAsync(
        OverrideDbContext dbContext,
        string rawCategory,
        CancellationToken cancellationToken)
    {
        var category = IndependentAssessmentCategories.Normalize(rawCategory);
        if (!IndependentAssessmentCategories.Allowed.Contains(category))
        {
            return null;
        }

        await EnsureDefaultTemplatesAsync(dbContext, cancellationToken);

        var template = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .FirstOrDefaultAsync(t => t.Category == category, cancellationToken);

        if (template is null || !template.IsActive || template.ActiveRevision is null ||
            template.ActiveRevision.Status != PromptRevisionStatuses.Published)
        {
            return null;
        }

        return new PublishedPromptDetailDto(
            Category: template.Category,
            CategoryLabel: IndependentAssessmentCategories.DisplayLabel(template.Category),
            Name: template.Name,
            Description: template.Description,
            RevisionNumber: template.ActiveRevision.RevisionNumber,
            TemplateContent: template.ActiveRevision.TemplateContent,
            PublishedAtUtc: template.ActiveRevision.PublishedAtUtc ?? template.ActiveRevision.UpdatedAtUtc,
            Placeholders: AssessmentPromptPlaceholders.Required,
            MaxQuestions: IndependentAssessmentLimits.MaxQuestions);
    }

    public static async Task<IReadOnlyList<AdminPromptTemplateSummaryDto>> AdminListAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplatesAsync(dbContext, cancellationToken);

        var templates = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .Include(t => t.Revisions)
            .ToListAsync(cancellationToken);

        var map = templates.ToDictionary(t => t.Category, StringComparer.OrdinalIgnoreCase);
        return OrderedCategories.Where(map.ContainsKey).Select(cat =>
        {
            var t = map[cat];
            var latest = t.Revisions.Count > 0 ? t.Revisions.Max(r => r.RevisionNumber) : 0;
            var status = !t.IsActive
                ? "Inactive"
                : t.ActiveRevision is not null ? "Published" : "Draft Only";
            return new AdminPromptTemplateSummaryDto(
                Id: t.Id,
                Category: t.Category,
                CategoryLabel: IndependentAssessmentCategories.DisplayLabel(t.Category),
                Name: t.Name,
                Description: t.Description,
                IsActive: t.IsActive,
                PublicationStatus: status,
                ActiveRevisionNumber: t.ActiveRevision?.RevisionNumber,
                LatestRevisionNumber: latest,
                RevisionCount: t.Revisions.Count,
                UpdatedAtUtc: t.UpdatedAtUtc);
        }).ToList();
    }

    public static async Task<AdminPromptTemplateDetailDto?> AdminGetDetailAsync(
        OverrideDbContext dbContext,
        string rawCategory,
        CancellationToken cancellationToken)
    {
        var category = IndependentAssessmentCategories.Normalize(rawCategory);
        if (!IndependentAssessmentCategories.Allowed.Contains(category))
        {
            return null;
        }

        await EnsureDefaultTemplatesAsync(dbContext, cancellationToken);

        var template = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == category, cancellationToken);

        if (template is null) return null;

        return new AdminPromptTemplateDetailDto(
            Id: template.Id,
            Category: template.Category,
            CategoryLabel: IndependentAssessmentCategories.DisplayLabel(template.Category),
            Name: template.Name,
            Description: template.Description,
            IsActive: template.IsActive,
            ActiveRevisionId: template.ActiveRevisionId,
            ActiveRevisionNumber: template.ActiveRevision?.RevisionNumber,
            UpdatedAtUtc: template.UpdatedAtUtc,
            RequiredPlaceholders: AssessmentPromptPlaceholders.Required,
            Revisions: template.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .Select(r => new AdminPromptRevisionDto(
                    Id: r.Id,
                    RevisionNumber: r.RevisionNumber,
                    Status: r.Status,
                    ChangeSummary: r.ChangeSummary,
                    TemplateContent: r.TemplateContent,
                    IsActivePublished: template.ActiveRevisionId == r.Id,
                    PublishedAtUtc: r.PublishedAtUtc,
                    CreatedAtUtc: r.CreatedAtUtc,
                    UpdatedAtUtc: r.UpdatedAtUtc))
                .ToList());
    }

    public static Dictionary<string, string> BuildSampleValues(PromptPreviewSampleInput? sample)
    {
        var focus = string.IsNullOrWhiteSpace(sample?.FocusAreas)
            ? "Cover the subject comprehensively across core concepts, practical trade-offs, edge cases, and production best practices."
            : sample!.FocusAreas!.Trim();

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AssessmentPromptPlaceholders.Subject] = string.IsNullOrWhiteSpace(sample?.Subject) ? "Entity Framework Core" : sample!.Subject!.Trim(),
            [AssessmentPromptPlaceholders.Difficulty] = string.IsNullOrWhiteSpace(sample?.Difficulty) ? "Intermediate" : sample!.Difficulty!.Trim(),
            [AssessmentPromptPlaceholders.ExperienceYears] = string.IsNullOrWhiteSpace(sample?.ExperienceYears) ? "4" : sample!.ExperienceYears!.Trim(),
            [AssessmentPromptPlaceholders.QuestionCount] = (sample?.QuestionCount is >= 1 and <= IndependentAssessmentLimits.MaxQuestions ? sample.QuestionCount.Value : 10).ToString(),
            [AssessmentPromptPlaceholders.ProgrammingLanguage] = string.IsNullOrWhiteSpace(sample?.ProgrammingLanguage) ? "C# / .NET" : sample!.ProgrammingLanguage!.Trim(),
            [AssessmentPromptPlaceholders.FocusAreas] = focus
        };
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, PromptValidationResult? Validation, AdminPromptRevisionDto? Revision)>
        SaveDraftAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            string rawCategory,
            string? name,
            string? description,
            string content,
            string? changeSummary,
            CancellationToken cancellationToken)
    {
        var category = IndependentAssessmentCategories.Normalize(rawCategory);
        if (!IndependentAssessmentCategories.Allowed.Contains(category))
        {
            return (false, StatusCodes.Status400BadRequest, "Unsupported assessment category.", null, null);
        }

        await EnsureDefaultTemplatesAsync(dbContext, cancellationToken);

        var validation = AssessmentPromptValidator.ValidateTemplate(category, content);
        if (string.IsNullOrWhiteSpace(content) || content.Length > AssessmentPromptLimits.MaxTemplateLength)
        {
            return (false, StatusCodes.Status400BadRequest, "Template content is empty or exceeds maximum length.", validation, null);
        }

        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == category, cancellationToken);

        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Prompt template not found.", validation, null);
        }

        var now = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var trimmedName = name.Trim();
            template.Name = trimmedName.Length > AssessmentPromptLimits.MaxNameLength
                ? trimmedName[..AssessmentPromptLimits.MaxNameLength]
                : trimmedName;
        }

        if (description is not null)
        {
            var trimmedDesc = description.Trim();
            template.Description = string.IsNullOrEmpty(trimmedDesc)
                ? null
                : trimmedDesc.Length > AssessmentPromptLimits.MaxDescriptionLength
                    ? trimmedDesc[..AssessmentPromptLimits.MaxDescriptionLength]
                    : trimmedDesc;
        }

        var nextRevision = template.Revisions.Count > 0 ? template.Revisions.Max(r => r.RevisionNumber) + 1 : 1;
        var summary = string.IsNullOrWhiteSpace(changeSummary)
            ? $"Draft revision {nextRevision}"
            : changeSummary.Trim().Length > AssessmentPromptLimits.MaxChangeSummaryLength
                ? changeSummary.Trim()[..AssessmentPromptLimits.MaxChangeSummaryLength]
                : changeSummary.Trim();

        var revision = new AssessmentPromptRevision
        {
            Id = Guid.NewGuid(),
            TemplateId = template.Id,
            RevisionNumber = nextRevision,
            TemplateContent = content,
            Status = PromptRevisionStatuses.Draft,
            ChangeSummary = summary,
            CreatedByUserId = adminUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;
        dbContext.AssessmentPromptRevisions.Add(revision);

        WriteAudit(dbContext, adminUserId, "AssessmentPromptDraftSaved", template.Id.ToString(), new
        {
            category = template.Category,
            revisionId = revision.Id,
            revisionNumber = revision.RevisionNumber,
            validationEligible = validation.EligibleForPublish
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return (true, StatusCodes.Status201Created, null, validation, new AdminPromptRevisionDto(
            revision.Id, revision.RevisionNumber, revision.Status, revision.ChangeSummary,
            revision.TemplateContent, false, revision.PublishedAtUtc, revision.CreatedAtUtc, revision.UpdatedAtUtc));
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, PromptValidationResult? Validation)>
        PublishRevisionAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            string rawCategory,
            Guid revisionId,
            bool isRestore,
            CancellationToken cancellationToken)
    {
        var category = IndependentAssessmentCategories.Normalize(rawCategory);
        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == category, cancellationToken);

        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Prompt template not found.", null);
        }

        var revision = template.Revisions.FirstOrDefault(r => r.Id == revisionId);
        if (revision is null)
        {
            return (false, StatusCodes.Status404NotFound, "Revision not found for this category.", null);
        }

        var validation = AssessmentPromptValidator.ValidateTemplate(category, revision.TemplateContent);
        if (!validation.EligibleForPublish)
        {
            return (false, StatusCodes.Status400BadRequest,
                "Revision is not eligible for publication because validation failed.", validation);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var existing in template.Revisions)
        {
            if (existing.Id != revision.Id && existing.Status == PromptRevisionStatuses.Published)
            {
                existing.Status = PromptRevisionStatuses.Archived;
                existing.UpdatedAtUtc = now;
            }
        }

        revision.Status = PromptRevisionStatuses.Published;
        revision.PublishedAtUtc = now;
        revision.PublishedByUserId = adminUserId;
        revision.UpdatedAtUtc = now;

        template.ActiveRevisionId = revision.Id;
        template.IsActive = true;
        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;

        WriteAudit(
            dbContext,
            adminUserId,
            isRestore ? "AssessmentPromptRevisionRestored" : "AssessmentPromptRevisionPublished",
            template.Id.ToString(),
            new
            {
                category = template.Category,
                revisionId = revision.Id,
                revisionNumber = revision.RevisionNumber
            });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null, validation);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error)> SetActiveStatusAsync(
        OverrideDbContext dbContext,
        Guid adminUserId,
        string rawCategory,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var category = IndependentAssessmentCategories.Normalize(rawCategory);
        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.ActiveRevision)
            .FirstOrDefaultAsync(t => t.Category == category, cancellationToken);

        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Prompt template not found.");
        }

        if (isActive && template.ActiveRevision is null)
        {
            return (false, StatusCodes.Status400BadRequest,
                "Cannot activate a template without a published revision. Publish a revision first.");
        }

        template.IsActive = isActive;
        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = DateTimeOffset.UtcNow;

        WriteAudit(
            dbContext,
            adminUserId,
            isActive ? "AssessmentPromptActivated" : "AssessmentPromptDeactivated",
            template.Id.ToString(),
            new { category = template.Category, isActive });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null);
    }

    private static void WriteAudit(
        OverrideDbContext dbContext,
        Guid adminUserId,
        string action,
        string targetId,
        object metadata)
    {
        dbContext.AdminAuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminUserId = adminUserId,
            Action = action,
            TargetType = "AssessmentPromptTemplate",
            TargetId = targetId,
            Result = "Succeeded",
            MetadataJson = JsonSerializer.Serialize(metadata),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}
