using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Prompts;

namespace Override.Api.Library;

public static class UniversalKnowledgePromptPlaceholders
{
    public const string TopicName = "topicName";
    public const string Category = "category";
    public const string ExistingSource = "existingSource";
    public const string LearningObjectives = "learningObjectives";
    public const string ProgrammingLanguage = "programmingLanguage";
    public const string AdditionalRequirements = "additionalRequirements";

    public static readonly IReadOnlyList<string> Required =
    [
        TopicName,
        Category,
        ExistingSource,
        LearningObjectives,
        ProgrammingLanguage,
        AdditionalRequirements
    ];

    public static readonly HashSet<string> SupportedSet = new(Required, StringComparer.Ordinal);
}

public static partial class UniversalKnowledgePromptDefaults
{
    public const string CategoryKey = "knowledge_universal";
    public const string DefaultName = "Universal Knowledge Library — Tagged Markdown Generation Prompt";
    public const string DefaultDescription =
        "Generates one comprehensive, adaptive OVERRIDE Universal Knowledge Tagged Markdown document (formatVersion \"1.0\") without mandatory difficulty-level duplication.";

    public const string DefaultTemplate = """
You are an expert software architect, principal engineer, and technical educator authoring a comprehensive learning guide for the **OVERRIDE Knowledge Library**.

Generate **one single, complete, import-ready Tagged Markdown file** (`formatVersion: "1.0"`) for the subject below.

## Learning Subject Parameters
- **Topic / Subject Name:** {{topicName}}
- **Category:** {{category}}
- **Existing Source Material (if any):** {{existingSource}}
- **Learning Objectives / Focus Areas:** {{learningObjectives}}
- **Programming Language / Stack (if applicable):** {{programmingLanguage}}
- **Additional Requirements:** {{additionalRequirements}}

## Mandatory Authoring Rules
1. **Research and synthesize completely:** Cover the full subject and relevant subtopics with deep technical accuracy. If source material is provided, preserve all meaningful technical substance, correct outdated or inaccurate claims, and supplement missing explanations.
2. **One universal learning document (NO difficulty duplication):** Do NOT create separate Beginner, Intermediate, and Advanced versions of the same content. Progress naturally from foundational concepts to internal mechanics, practical implementation, production engineering, trade-offs, and troubleshooting.
3. **Choose the best adaptive structure:**
   - **Focused topic** (e.g., AI Agent Skills, Circuit Breaker): Use flat `<!-- @section: ... -->` directives directly. Do NOT invent artificial chapters or concepts.
   - **Comprehensive subject** (e.g., Entity Framework Core): Organize into `<!-- @chapter: ... -->`, optional `<!-- @concept: ... -->`, and `<!-- @section: ... -->`.
4. **Optional descriptive section labels:** Where helpful, attach `| label: Fundamental`, `Deep Dive`, `Practical`, `Production`, `Interview`, or `Troubleshooting` to `@section`. These are descriptive labels only, not separate learning paths.
5. **High-density educational content:** Include clear explanations, real-world scenarios, runnable code examples, terminal/config examples, Mermaid diagrams, comparison tables, callouts, checklists, practical exercises with solutions, interview questions and answers, and inline quizzes where useful.
6. **Explain engineering depth:** Cover internal workings, benefits, drawbacks, limitations, security, testing, performance, troubleshooting, and production trade-offs wherever relevant.
7. **Stable lowercase kebab-case IDs & clean headings:** Every `@chapter`, `@concept`, and `@section` ID must be unique lowercase kebab-case (e.g., `foundations`, `dbcontext-lifecycle`). Do NOT add manual structural numbering (e.g., `1.`, `2.1`) to headings; OVERRIDE handles layout and navigation.
8. **Strict format compliance:** Return **one complete `.md` file** starting with YAML front matter (`---`) using ONLY the exact supported syntax below. Do NOT put structural directives inside fenced code blocks. Do NOT include `<script>`, `<iframe>`, or executable HTML.

## Exact Supported Universal Tagged Markdown Grammar (`formatVersion: "1.0"`)

### YAML Front Matter
```yaml
---
formatVersion: "1.0"
title: "{{topicName}}"
shortDescription: "Clear one-sentence summary of what the learner will master."
category: "{{category}}"
tags: [tag-one, tag-two]
estimatedMinutes: 60
prerequisites: []
relatedTopics: []
---
```

### Structural Directives
- `<!-- @chapter: chapter-id -->` followed by `# Chapter Title` (optional; for comprehensive subjects)
- `<!-- @concept: concept-id -->` followed by `## Concept Title` (optional; inside a `@chapter`)
- `<!-- @section: section-id | label: Optional Label -->` followed by a Markdown heading (`#`, `##`, or `###`) — required for every trackable learning section.

### Optional Inline Directives (inside a `@section`)
- `<!-- @callout: Title | tone: info|warning|tip|danger -->`
- `<!-- @note: Title -->`
- `<!-- @checklist: Title -->` (bullet items `- item`)
- `<!-- @exercise: Title -->`
- `<!-- @interview: Question -->`
- `<!-- @flashcard: Prompt -->`
- `<!-- @quiz: Question -->` (with `- [ ]` wrong options, `- [x]` correct option, and optional `Explanation: ...`)

### Standard Markdown (no directives needed)
Ordinary paragraphs, headings, lists, Markdown tables, fenced code blocks (with language tag and optional `file=...`), and `mermaid` fenced code blocks work directly.

## Begin Generation
Generate the single complete OVERRIDE Universal Knowledge Tagged Markdown (`.md`) document for **{{topicName}}** now.
""";
}

public static partial class UniversalKnowledgePromptService
{
    private static readonly SemaphoreSlim SeedLock = new(1, 1);

    [GeneratedRegex(@"\{\{([a-zA-Z][a-zA-Z0-9_]*)\}\}")]
    private static partial Regex PlaceholderRegex();

    public static PromptValidationResult ValidateTemplate(string? content)
    {
        var errors = new List<PromptValidationIssue>();

        if (string.IsNullOrWhiteSpace(content))
        {
            errors.Add(new("EMPTY_CONTENT", "Template content cannot be empty."));
            return new(false, false, errors, [], UniversalKnowledgePromptPlaceholders.Required.ToArray(), []);
        }

        if (content.Length > AssessmentPromptLimits.MaxTemplateLength)
        {
            errors.Add(new("MAX_LENGTH",
                $"Template content exceeds maximum allowed length of {AssessmentPromptLimits.MaxTemplateLength:N0} characters."));
        }

        var foundSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in PlaceholderRegex().Matches(content))
        {
            foundSet.Add(match.Groups[1].Value);
        }

        var missing = UniversalKnowledgePromptPlaceholders.Required
            .Where(p => !foundSet.Contains(p))
            .ToList();

        var unsupported = foundSet
            .Where(p => !UniversalKnowledgePromptPlaceholders.SupportedSet.Contains(p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        if (missing.Count > 0)
        {
            errors.Add(new("MISSING_PLACEHOLDERS",
                $"Missing required placeholder(s): {string.Join(", ", missing.Select(m => "{{" + m + "}}"))}."));
        }

        if (unsupported.Count > 0)
        {
            errors.Add(new("UNSUPPORTED_PLACEHOLDERS",
                $"Unsupported placeholder(s): {string.Join(", ", unsupported.Select(u => "{{" + u + "}}"))}."));
        }

        var requiredMarkers = new[] { "formatVersion", "\"1.0\"", "@section" };
        var missingMarkers = requiredMarkers.Where(m => !content.Contains(m, StringComparison.Ordinal)).ToList();
        if (missingMarkers.Count > 0)
        {
            errors.Add(new("MISSING_CONTRACT",
                $"Template must reference the Universal Tagged Markdown markers: {string.Join(", ", missingMarkers)}."));
        }

        var isValid = errors.Count == 0;
        return new(
            IsValid: isValid,
            EligibleForPublish: isValid,
            Errors: errors,
            FoundPlaceholders: foundSet.OrderBy(x => x, StringComparer.Ordinal).ToList(),
            MissingPlaceholders: missing,
            UnsupportedPlaceholders: unsupported);
    }

    public static async Task EnsureDefaultTemplateAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await SeedLock.WaitAsync(cancellationToken);
        try
        {
            var exists = await dbContext.AssessmentPromptTemplates
                .AsNoTracking()
                .AnyAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);
            if (exists) return;

            var now = DateTimeOffset.UtcNow;
            var templateId = Guid.NewGuid();
            var revisionId = Guid.NewGuid();

            var template = new AssessmentPromptTemplate
            {
                Id = templateId,
                Category = UniversalKnowledgePromptDefaults.CategoryKey,
                Name = UniversalKnowledgePromptDefaults.DefaultName,
                Description = UniversalKnowledgePromptDefaults.DefaultDescription,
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
                TemplateContent = UniversalKnowledgePromptDefaults.DefaultTemplate,
                Status = PromptRevisionStatuses.Published,
                ChangeSummary = "Initial default Universal Knowledge Library Tagged Markdown generation prompt.",
                PublishedAtUtc = now,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.AssessmentPromptTemplates.Add(template);
            dbContext.AssessmentPromptRevisions.Add(revision);
            await dbContext.SaveChangesAsync(cancellationToken);

            template.ActiveRevisionId = revisionId;
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
        }
        finally
        {
            SeedLock.Release();
        }
    }

    public static async Task<object?> GetPublishedAsync(OverrideDbContext dbContext, CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var template = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .FirstOrDefaultAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);

        if (template is null || !template.IsActive || template.ActiveRevision is null ||
            template.ActiveRevision.Status != PromptRevisionStatuses.Published)
        {
            return null;
        }

        return new
        {
            category = template.Category,
            name = template.Name,
            description = template.Description,
            revisionNumber = template.ActiveRevision.RevisionNumber,
            templateContent = template.ActiveRevision.TemplateContent,
            publishedAtUtc = template.ActiveRevision.PublishedAtUtc ?? template.ActiveRevision.UpdatedAtUtc,
            placeholders = UniversalKnowledgePromptPlaceholders.Required
        };
    }

    public static async Task<object?> AdminGetDetailAsync(OverrideDbContext dbContext, CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var template = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);

        if (template is null) return null;

        return new
        {
            id = template.Id,
            category = template.Category,
            name = template.Name,
            description = template.Description,
            isActive = template.IsActive,
            activeRevisionId = template.ActiveRevisionId,
            activeRevisionNumber = template.ActiveRevision?.RevisionNumber,
            updatedAtUtc = template.UpdatedAtUtc,
            requiredPlaceholders = UniversalKnowledgePromptPlaceholders.Required,
            revisions = template.Revisions
                .OrderByDescending(r => r.RevisionNumber)
                .Select(r => new
                {
                    id = r.Id,
                    revisionNumber = r.RevisionNumber,
                    status = r.Status,
                    changeSummary = r.ChangeSummary,
                    templateContent = r.TemplateContent,
                    isActivePublished = template.ActiveRevisionId == r.Id,
                    publishedAtUtc = r.PublishedAtUtc,
                    createdAtUtc = r.CreatedAtUtc,
                    updatedAtUtc = r.UpdatedAtUtc
                })
                .ToList()
        };
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, PromptValidationResult? Validation, object? Revision)>
        SaveDraftAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            string? name,
            string? description,
            string content,
            string? changeSummary,
            CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var validation = ValidateTemplate(content);
        if (string.IsNullOrWhiteSpace(content) || content.Length > AssessmentPromptLimits.MaxTemplateLength)
        {
            return (false, StatusCodes.Status400BadRequest, "Template content is empty or exceeds maximum length.", validation, null);
        }

        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);
        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Universal knowledge prompt template not found.", validation, null);
        }

        var now = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var trimmed = name.Trim();
            template.Name = trimmed.Length > AssessmentPromptLimits.MaxNameLength ? trimmed[..AssessmentPromptLimits.MaxNameLength] : trimmed;
        }
        if (description is not null)
        {
            var trimmedDesc = description.Trim();
            template.Description = string.IsNullOrEmpty(trimmedDesc) ? null :
                trimmedDesc.Length > AssessmentPromptLimits.MaxDescriptionLength ? trimmedDesc[..AssessmentPromptLimits.MaxDescriptionLength] : trimmedDesc;
        }

        var nextRev = template.Revisions.Count > 0 ? template.Revisions.Max(r => r.RevisionNumber) + 1 : 1;
        var summary = string.IsNullOrWhiteSpace(changeSummary)
            ? $"Draft revision {nextRev}"
            : changeSummary.Trim().Length > AssessmentPromptLimits.MaxChangeSummaryLength
                ? changeSummary.Trim()[..AssessmentPromptLimits.MaxChangeSummaryLength]
                : changeSummary.Trim();

        var rev = new AssessmentPromptRevision
        {
            Id = Guid.NewGuid(),
            TemplateId = template.Id,
            RevisionNumber = nextRev,
            TemplateContent = content,
            Status = PromptRevisionStatuses.Draft,
            ChangeSummary = summary,
            CreatedByUserId = adminUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;
        dbContext.AssessmentPromptRevisions.Add(rev);
        ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId, "UniversalKnowledgePromptDraftSaved", "PromptTemplate",
            template.Id.ToString(), template.Name, rev.RevisionNumber, "Succeeded", null,
            new { revisionId = rev.Id, validationEligible = validation.EligibleForPublish });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status201Created, null, validation, new
        {
            id = rev.Id,
            revisionNumber = rev.RevisionNumber,
            status = rev.Status,
            changeSummary = rev.ChangeSummary,
            templateContent = rev.TemplateContent,
            isActivePublished = false,
            publishedAtUtc = rev.PublishedAtUtc,
            createdAtUtc = rev.CreatedAtUtc,
            updatedAtUtc = rev.UpdatedAtUtc
        });
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, PromptValidationResult? Validation)>
        PublishRevisionAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            Guid revisionId,
            CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);
        if (template is null)
            return (false, StatusCodes.Status404NotFound, "Universal knowledge prompt template not found.", null);

        var rev = template.Revisions.FirstOrDefault(r => r.Id == revisionId);
        if (rev is null)
            return (false, StatusCodes.Status404NotFound, "Prompt revision not found.", null);

        var validation = ValidateTemplate(rev.TemplateContent);
        if (!validation.EligibleForPublish)
            return (false, StatusCodes.Status400BadRequest, "Prompt revision failed validation and cannot be published.", validation);

        var now = DateTimeOffset.UtcNow;
        foreach (var other in template.Revisions.Where(r => r.Id != rev.Id && r.Status == PromptRevisionStatuses.Published))
        {
            other.Status = PromptRevisionStatuses.Archived;
            other.UpdatedAtUtc = now;
        }

        rev.Status = PromptRevisionStatuses.Published;
        rev.PublishedByUserId = adminUserId;
        rev.PublishedAtUtc = now;
        rev.UpdatedAtUtc = now;
        template.ActiveRevisionId = rev.Id;
        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;

        ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId, "UniversalKnowledgePromptPublished", "PromptTemplate",
            template.Id.ToString(), template.Name, rev.RevisionNumber, "Succeeded", null, new { revisionId = rev.Id });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null, validation);
    }

    public static async Task<(bool Ok, int StatusCode, string? Error, object? Revision)>
        RollbackRevisionAsync(
            OverrideDbContext dbContext,
            Guid adminUserId,
            Guid revisionId,
            CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == UniversalKnowledgePromptDefaults.CategoryKey, cancellationToken);
        if (template is null)
            return (false, StatusCodes.Status404NotFound, "Universal knowledge prompt template not found.", null);

        var source = template.Revisions.FirstOrDefault(r => r.Id == revisionId);
        if (source is null)
            return (false, StatusCodes.Status404NotFound, "Source prompt revision not found.", null);

        var validation = ValidateTemplate(source.TemplateContent);
        if (!validation.EligibleForPublish)
            return (false, StatusCodes.Status400BadRequest, "Source prompt revision fails current validation and cannot be restored.", null);

        var now = DateTimeOffset.UtcNow;
        foreach (var other in template.Revisions.Where(r => r.Status == PromptRevisionStatuses.Published))
        {
            other.Status = PromptRevisionStatuses.Archived;
            other.UpdatedAtUtc = now;
        }

        var nextRev = template.Revisions.Max(r => r.RevisionNumber) + 1;
        var restored = new AssessmentPromptRevision
        {
            Id = Guid.NewGuid(),
            TemplateId = template.Id,
            RevisionNumber = nextRev,
            TemplateContent = source.TemplateContent,
            Status = PromptRevisionStatuses.Published,
            ChangeSummary = $"Rolled back to revision {source.RevisionNumber}.",
            CreatedByUserId = adminUserId,
            PublishedByUserId = adminUserId,
            PublishedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        template.ActiveRevisionId = restored.Id;
        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;
        dbContext.AssessmentPromptRevisions.Add(restored);

        ContentLifecycleEndpoints.AddAuditLog(dbContext, adminUserId, "UniversalKnowledgePromptRollback", "PromptTemplate",
            template.Id.ToString(), template.Name, nextRev, "Succeeded", $"Rolled back from revision {source.RevisionNumber}", null);

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null, new
        {
            id = restored.Id,
            revisionNumber = restored.RevisionNumber,
            status = restored.Status,
            changeSummary = restored.ChangeSummary,
            isActivePublished = true,
            publishedAtUtc = restored.PublishedAtUtc
        });
    }
}
