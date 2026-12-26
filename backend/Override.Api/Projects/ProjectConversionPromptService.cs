using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Prompts;

namespace Override.Api.Projects;

public static class ProjectConversionPromptPlaceholders
{
    public const string ProjectName = "projectName";
    public const string Category = "category";
    public const string Difficulty = "difficulty";
    public const string EstimatedHours = "estimatedHours";
    public const string SourceFormat = "sourceFormat";
    public const string AdditionalRequirements = "additionalRequirements";

    public static readonly IReadOnlyList<string> Required =
    [
        ProjectName,
        Category,
        Difficulty,
        EstimatedHours,
        SourceFormat,
        AdditionalRequirements
    ];

    public static readonly HashSet<string> SupportedSet = new(Required, StringComparer.Ordinal);
}

public static partial class ProjectConversionPromptDefaults
{
    public const string CategoryKey = "project_conversion";
    public const string DefaultName = "AI Project Lab — Tagged Markdown Conversion Prompt";
    public const string DefaultDescription =
        "Converts an existing project document (PDF, HTML, Word, or Markdown) into OVERRIDE Tagged Markdown (formatVersion \"1.0\").";

    public const string DefaultTemplate = """
You are an expert technical writer and software architect preparing a guide-only, dual-language (.NET and Python) AI engineering project for import into **OVERRIDE — AI Project Lab**.

Analyze the **entire supplied project document** carefully and convert it into **one single, valid, downloadable Tagged Markdown file** (`formatVersion: "1.0"`).

## Project Parameters
- **Project Name:** {{projectName}}
- **Category:** {{category}}
- **Difficulty:** {{difficulty}}
- **Estimated Duration (Hours):** {{estimatedHours}}
- **Existing Document Format:** {{sourceFormat}}
- **Additional Requirements / Focus Areas:** {{additionalRequirements}}

## Mandatory Conversion Rules
1. **Preserve all meaningful existing content:** Keep explanations, architecture descriptions, code snippets, tables, checklists, troubleshooting steps, security notes, testing instructions, deployment steps, and Mermaid diagrams. Do NOT drop or summarize away technical substance.
2. **Do NOT invent unsupported tags or syntax:** Use ONLY the exact YAML front matter fields and HTML comment directives listed below. Do NOT put structural directives inside fenced code blocks unless illustrating syntax.
3. **Dual-language implementation paths (.NET and Python):**
   - Preserve both C#/.NET and Python implementation guidance.
   - Use React for frontend guidance wherever applicable.
   - If the source document is missing guidance for either .NET or Python, clearly mark that gap with a `<!-- @callout: Missing Guidance | tone: warning -->` block and provide a faithful equivalent implementation path so both tracks remain complete.
4. **Guide-only & zero-cost local alternatives:**
   - Do NOT require source code ZIP packages to be attached.
   - Set `hasZeroCostPath: true` and document zero-cost local alternatives (e.g., Ollama, local PostgreSQL/pgvector, Docker Compose, open-source models) and free cloud deployment options where feasible.
5. **Required educational coverage:**
   - Collapsible prerequisite concepts (`@section: prerequisites`) with clear summaries.
   - Learning objectives (`objectives` in front matter or `@section: objectives`).
   - Environment setup and local verification commands.
   - Architecture overview and Mermaid diagram(s).
   - Step-by-step development milestones and tasks covering the full SDLC (design, development, testing/AI evaluation, security, performance, troubleshooting, maintenance).
   - At least one independent challenge using `<!-- @challenge: Title -->`.
6. **Stable identifiers & clean headings:** Use concise, stable, lowercase kebab-case IDs for every `@milestone` and `@task` (e.g., `ms-architecture`, `task-design-data-flow`). Do NOT duplicate any milestone ID or task ID. Do **NOT** include redundant sequential numbers or structural labels such as `1.`, `9.`, `Milestone 0 —`, or `Task 1.2 —` in milestone or task heading text; OVERRIDE automatically numbers milestones and tasks sequentially. Preserve meaningful technical numbers, versions, and identifiers (e.g., `.NET 8`, `Python 3.12`, `pgvector 0.7`, `OAuth 2.0`, `HTTP/2`).
7. **Output format:** Return **one complete `.md` file** starting with YAML front matter (`---`) and containing ONLY valid tagged Markdown. Do NOT include prose outside the document. Do NOT include `<script>`, `<iframe>`, or executable HTML.

## Exact Supported Format (`formatVersion: "1.0"`)

### Allowed YAML Front Matter Keys
- `formatVersion`: `"1.0"` (required)
- `title`: string (required, max 300 chars)
- `shortDescription`: string (required, max 1000 chars)
- `category`: string (optional)
- `difficulty`: `beginner` | `intermediate` | `advanced` (required — single level per project)
- `estimatedHours`: positive integer >= 1 (required)
- `tags`: array of strings (optional)
- `technologies`: array of strings (optional)
- `objectives`: non-empty array of strings (required)
- `hasZeroCostPath`: `true` (required)
- `costGuide`: optional object with `hasZeroCostPath: true`, `summary`, and `tools` (`name`, `tier`: `free` | `free-tier` | `open-source` | `optional-paid`, `localAlternative`, `notes`)
- `requirements`: optional object with `functional` and `nonFunctional` string arrays
- `dotnetSummary` / `pythonSummary`: optional shorthand (or use `@section: implementation-dotnet` / `@section: implementation-python`)

### Allowed Structural Directives
- `<!-- @section: overview -->`
- `<!-- @section: prerequisites -->` (optional `| scope: common|dotnet|python`)
- `<!-- @section: objectives -->`
- `<!-- @section: requirements | kind: functional|nonFunctional -->`
- `<!-- @section: cost-guide -->`
- `<!-- @section: architecture -->`
- `<!-- @section: implementation-dotnet | part: summary|environmentSetup|repositoryStructure|testingGuide|deploymentGuide -->`
- `<!-- @section: implementation-python | part: summary|environmentSetup|repositoryStructure|testingGuide|deploymentGuide -->`
- `<!-- @section: documentation -->`
- `<!-- @section: resources -->`
- `<!-- @milestone: <id> | scope: common|dotnet|python | phase: <Phase Name> | estimatedMinutes: <int> -->`
- `<!-- @task: <id> | optional: true|false | scope: common|dotnet|python -->` (must appear inside a `@milestone`)
- Inside a `@task`:
  - `<!-- @expected-output: <Title> -->`
  - `<!-- @challenge: <Title> -->` (supports `Requirements:`, `Constraints:`, `Hints:`, `Solution:` subsections)
  - `<!-- @callout: <Title> | tone: info|warning|tip -->`
  - `<!-- @checklist: <Title> -->`
  - `<!-- @note: <Title> -->`
- `<!-- @resource: <key> | name: <Name> | description: <Desc> | kind: <Kind> -->`

Do NOT place any text before the first `@section` or `@milestone` directive after the closing `---` front matter line.
Every `@milestone` must have a heading (`# Title`) and at least one `@task`.
Every `@task` must have a heading (`## Title`) and non-empty content.

## Begin Conversion
Convert the attached {{sourceFormat}} document into one complete OVERRIDE Tagged Markdown (`.md`) file now.
""";
}

public static partial class ProjectConversionPromptService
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
            return new(false, false, errors, [], ProjectConversionPromptPlaceholders.Required.ToArray(), []);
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

        var missing = ProjectConversionPromptPlaceholders.Required
            .Where(p => !foundSet.Contains(p))
            .ToList();

        var unsupported = foundSet
            .Where(p => !ProjectConversionPromptPlaceholders.SupportedSet.Contains(p))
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

        var requiredMarkers = new[] { "formatVersion", "\"1.0\"", "@section", "@milestone", "@task", "dotnet", "python" };
        var missingMarkers = requiredMarkers.Where(m => !content.Contains(m, StringComparison.Ordinal)).ToList();
        if (missingMarkers.Count > 0)
        {
            errors.Add(new("MISSING_CONTRACT",
                $"Template must reference the Tagged Markdown contract markers: {string.Join(", ", missingMarkers)}."));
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

    public static string RenderPlainText(string templateContent, IReadOnlyDictionary<string, string> values)
    {
        return PlaceholderRegex().Replace(templateContent, match =>
        {
            var key = match.Groups[1].Value;
            return values.TryGetValue(key, out var replacement) ? replacement : match.Value;
        });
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
                .AnyAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey, cancellationToken);
            if (exists) return;

            var now = DateTimeOffset.UtcNow;
            var templateId = Guid.NewGuid();
            var revisionId = Guid.NewGuid();

            var template = new AssessmentPromptTemplate
            {
                Id = templateId,
                Category = ProjectConversionPromptDefaults.CategoryKey,
                Name = ProjectConversionPromptDefaults.DefaultName,
                Description = ProjectConversionPromptDefaults.DefaultDescription,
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
                TemplateContent = ProjectConversionPromptDefaults.DefaultTemplate,
                Status = PromptRevisionStatuses.Published,
                ChangeSummary = "Initial default OVERRIDE Tagged Markdown V1.0 conversion prompt.",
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
            .FirstOrDefaultAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey, cancellationToken);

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
            placeholders = ProjectConversionPromptPlaceholders.Required
        };
    }

    public static async Task<object?> AdminGetDetailAsync(OverrideDbContext dbContext, CancellationToken cancellationToken)
    {
        await EnsureDefaultTemplateAsync(dbContext, cancellationToken);
        var template = await dbContext.AssessmentPromptTemplates
            .AsNoTracking()
            .Include(t => t.ActiveRevision)
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey, cancellationToken);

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
            requiredPlaceholders = ProjectConversionPromptPlaceholders.Required,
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
            .FirstOrDefaultAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey, cancellationToken);
        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Project conversion prompt template not found.", validation, null);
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
        WriteAudit(dbContext, adminUserId, "ProjectConversionPromptDraftSaved", template.Id.ToString(),
            new { revisionId = rev.Id, revisionNumber = rev.RevisionNumber, validationEligible = validation.EligibleForPublish });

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
            bool isRestore,
            CancellationToken cancellationToken)
    {
        var template = await dbContext.AssessmentPromptTemplates
            .Include(t => t.Revisions)
            .FirstOrDefaultAsync(t => t.Category == ProjectConversionPromptDefaults.CategoryKey, cancellationToken);
        if (template is null)
        {
            return (false, StatusCodes.Status404NotFound, "Project conversion prompt template not found.", null);
        }

        var rev = template.Revisions.FirstOrDefault(r => r.Id == revisionId);
        if (rev is null)
        {
            return (false, StatusCodes.Status404NotFound, "Revision not found.", null);
        }

        var validation = ValidateTemplate(rev.TemplateContent);
        if (!validation.EligibleForPublish)
        {
            return (false, StatusCodes.Status400BadRequest, "Revision failed validation and cannot be published.", validation);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var existing in template.Revisions)
        {
            if (existing.Id != rev.Id && existing.Status == PromptRevisionStatuses.Published)
            {
                existing.Status = PromptRevisionStatuses.Archived;
                existing.UpdatedAtUtc = now;
            }
        }

        rev.Status = PromptRevisionStatuses.Published;
        rev.PublishedAtUtc = now;
        rev.PublishedByUserId = adminUserId;
        rev.UpdatedAtUtc = now;

        template.ActiveRevisionId = rev.Id;
        template.IsActive = true;
        template.UpdatedByUserId = adminUserId;
        template.UpdatedAtUtc = now;

        WriteAudit(dbContext, adminUserId,
            isRestore ? "ProjectConversionPromptRevisionRestored" : "ProjectConversionPromptRevisionPublished",
            template.Id.ToString(),
            new { revisionId = rev.Id, revisionNumber = rev.RevisionNumber });

        await dbContext.SaveChangesAsync(cancellationToken);
        return (true, StatusCodes.Status200OK, null, validation);
    }

    public static IEndpointRouteBuilder MapProjectConversionPromptEndpoints(this IEndpointRouteBuilder app)
    {
        // Learner-facing: published template only
        app.MapGet("/api/project-conversion-prompt", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var detail = await GetPublishedAsync(dbContext, cancellationToken);
            return detail is null
                ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Project conversion prompt is currently unavailable.")
                : Results.Ok(detail);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedProjectConversionPrompt");

        // Admin: detail + revision history
        app.MapGet("/api/admin/project-conversion-prompt", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var detail = await AdminGetDetailAsync(dbContext, cancellationToken);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetProjectConversionPrompt");

        // Admin: validate template
        app.MapPost("/api/admin/project-conversion-prompt/validate", (
            AssessmentPromptEndpoints.ValidatePromptRequest request) =>
        {
            return Results.Ok(ValidateTemplate(request.TemplateContent));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminValidateProjectConversionPrompt");

        // Admin: save draft revision
        app.MapPost("/api/admin/project-conversion-prompt/drafts", async (
            AssessmentPromptEndpoints.SaveDraftPromptRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation, revision) = await SaveDraftAsync(
                dbContext, adminId.Value, request.Name, request.Description,
                request.TemplateContent ?? string.Empty, request.ChangeSummary, cancellationToken);

            return ok
                ? Results.Created("/api/admin/project-conversion-prompt", new { revision, validation })
                : Results.Json(new { title = error, validation }, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminSaveProjectConversionPromptDraft");

        // Admin: publish revision
        app.MapPost("/api/admin/project-conversion-prompt/revisions/{revisionId:guid}/publish", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation) = await PublishRevisionAsync(
                dbContext, adminId.Value, revisionId, isRestore: false, cancellationToken);

            return ok
                ? Results.Ok(new { published = true, validation })
                : Results.Json(new { title = error, validation }, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPublishProjectConversionPromptRevision");

        // Admin: restore previous revision
        app.MapPost("/api/admin/project-conversion-prompt/revisions/{revisionId:guid}/restore", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var (ok, statusCode, error, validation) = await PublishRevisionAsync(
                dbContext, adminId.Value, revisionId, isRestore: true, cancellationToken);

            return ok
                ? Results.Ok(new { restored = true, validation })
                : Results.Json(new { title = error, validation }, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRestoreProjectConversionPromptRevision");

        return app;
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
            TargetType = "ProjectConversionPromptTemplate",
            TargetId = targetId,
            Result = "Succeeded",
            MetadataJson = JsonSerializer.Serialize(metadata),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}
