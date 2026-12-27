using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;

namespace Override.Api.Projects;

public static class ProjectService
{
    public const string CategoryPrefix = "PCAT-";
    public const string ProjectPrefix = "PRJ-";
    public const string SupportedSchemaVersion = "1.0";

    public const int MaxProjectJsonBytes = 5 * 1024 * 1024;       // 5 MB
    public const int MaxSourceZipBytes = 15 * 1024 * 1024;        // 15 MB per ZIP (safe for DB-backed persistent storage)
    public const int MaxResourceFileBytes = 10 * 1024 * 1024;     // 10 MB per supporting file
    public const int MaxZipEntries = 2000;
    public const long MaxZipUncompressedBytes = 100L * 1024 * 1024; // 100 MB uncompressed cap
    public const double MaxCompressionRatio = 100.0;

    private static readonly SemaphoreSlim ImportLock = new(1, 1);

    private static readonly HashSet<string> AllowedBlockTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "markdown", "code", "mermaid", "callout", "table", "expectedOutput", "checklist", "challenge", "note"
    };

    private static readonly HashSet<string> AllowedResourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".csv", ".txt", ".md", ".yaml", ".yml", ".xml", ".sql", ".env.example", ".zip", ".pdf"
    };

    public static string GenerateCategoryId() => GeneratePrefixedId(CategoryPrefix);
    public static string GenerateProjectId() => GeneratePrefixedId(ProjectPrefix);

    private static string GeneratePrefixedId(string prefix)
    {
        var hex = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        return $"{prefix}{hex}";
    }

    public static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var sb = new StringBuilder(title.Length);
        var lastWasSpace = true;
        foreach (var ch in title.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                sb.Append(' ');
                lastWasSpace = true;
            }
        }
        return sb.ToString().Trim();
    }

    public static string ToSlug(string value)
    {
        var norm = NormalizeTitle(value).Replace(' ', '-');
        return string.IsNullOrWhiteSpace(norm) ? "item" : (norm.Length > 180 ? norm[..180] : norm);
    }

    public static string SanitizeFileName(string? fileName, string fallback = "package.zip")
    {
        if (string.IsNullOrWhiteSpace(fileName)) return fallback;
        var baseName = Path.GetFileName(fileName.Replace('\\', '/'));
        var cleaned = new StringBuilder(baseName.Length);
        foreach (var ch in baseName)
        {
            if (char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' or ' ')
            {
                cleaned.Append(ch);
            }
            else
            {
                cleaned.Append('_');
            }
        }
        var result = cleaned.ToString().Trim();
        if (string.IsNullOrWhiteSpace(result)) return fallback;
        return result.Length > 200 ? result[..200] : result;
    }

    public static string[] ParseStringArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var parsed = JsonSerializer.Deserialize<string[]>(json);
            return parsed?.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static string SerializeStringArray(IEnumerable<string>? items)
    {
        if (items is null) return "[]";
        var normalized = items
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return JsonSerializer.Serialize(normalized);
    }

    public static ZipValidationResult ValidateZipBytes(byte[] bytes, string fileName, bool isSourcePackage)
    {
        var maxBytes = isSourcePackage ? MaxSourceZipBytes : MaxResourceFileBytes;
        var safeName = SanitizeFileName(fileName, "source.zip");

        if (bytes.Length == 0)
        {
            return new ZipValidationResult(false, safeName, string.Empty, 0, "Uploaded ZIP file is empty.");
        }
        if (bytes.Length > maxBytes)
        {
            return new ZipValidationResult(false, safeName, string.Empty, 0,
                $"ZIP file exceeds the maximum allowed size of {maxBytes / (1024 * 1024)} MB.");
        }
        if (!safeName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return new ZipValidationResult(false, safeName, string.Empty, 0,
                "Source code package must be a .zip file.");
        }

        // Magic byte check: PK\x03\x04 (normal zip) or PK\x05\x06 (empty zip)
        if (bytes.Length < 4 || bytes[0] != 0x50 || bytes[1] != 0x4B ||
            !((bytes[2] == 0x03 && bytes[3] == 0x04) || (bytes[2] == 0x05 && bytes[3] == 0x06)))
        {
            return new ZipValidationResult(false, safeName, string.Empty, 0,
                "File content does not match a valid ZIP archive header.");
        }

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);

            if (archive.Entries.Count == 0)
            {
                return new ZipValidationResult(false, safeName, string.Empty, 0,
                    "ZIP archive contains no files.");
            }
            if (archive.Entries.Count > MaxZipEntries)
            {
                return new ZipValidationResult(false, safeName, string.Empty, 0,
                    $"ZIP archive exceeds the maximum allowed entry count ({MaxZipEntries}).");
            }

            long totalUncompressed = 0;
            foreach (var entry in archive.Entries)
            {
                var fullName = entry.FullName.Replace('\\', '/');
                if (string.IsNullOrEmpty(fullName) ||
                    fullName.StartsWith('/') ||
                    fullName.Contains("../", StringComparison.Ordinal) ||
                    fullName.Equals("..", StringComparison.Ordinal) ||
                    (fullName.Length >= 2 && char.IsLetter(fullName[0]) && fullName[1] == ':') ||
                    fullName.Any(ch => char.IsControl(ch)))
                {
                    return new ZipValidationResult(false, safeName, string.Empty, 0,
                        $"ZIP archive contains an unsafe entry path: '{fullName}'.");
                }

                totalUncompressed += entry.Length;
                if (totalUncompressed > MaxZipUncompressedBytes)
                {
                    return new ZipValidationResult(false, safeName, string.Empty, 0,
                        $"ZIP archive uncompressed size exceeds safety limit ({MaxZipUncompressedBytes / (1024 * 1024)} MB).");
                }

                if (entry.CompressedLength > 0 && entry.Length > 1024 * 1024)
                {
                    var ratio = (double)entry.Length / entry.CompressedLength;
                    if (ratio > MaxCompressionRatio)
                    {
                        return new ZipValidationResult(false, safeName, string.Empty, 0,
                            $"ZIP archive rejected due to suspicious compression ratio on '{fullName}'.");
                    }
                }
            }

            var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new ZipValidationResult(true, safeName, checksum, archive.Entries.Count, null);
        }
        catch (InvalidDataException)
        {
            return new ZipValidationResult(false, safeName, string.Empty, 0,
                "Uploaded file is corrupted or not a valid ZIP archive.");
        }
    }

    public static ResourceValidationResult ValidateResourceBytes(byte[] bytes, string fileName)
    {
        var safeName = SanitizeFileName(fileName, "resource.dat");
        if (bytes.Length == 0)
        {
            return new ResourceValidationResult(false, safeName, "application/octet-stream", string.Empty, 0, "Resource file is empty.");
        }
        if (bytes.Length > MaxResourceFileBytes)
        {
            return new ResourceValidationResult(false, safeName, "application/octet-stream", string.Empty, 0,
                $"Resource file exceeds maximum allowed size of {MaxResourceFileBytes / (1024 * 1024)} MB.");
        }

        var ext = Path.GetExtension(safeName);
        if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
        {
            var zipRes = ValidateZipBytes(bytes, safeName, isSourcePackage: false);
            return new ResourceValidationResult(zipRes.Valid, zipRes.SafeFileName, "application/zip", zipRes.Sha256Checksum, zipRes.EntryCount, zipRes.Error);
        }

        if (!AllowedResourceExtensions.Contains(ext) && !safeName.EndsWith(".env.example", StringComparison.OrdinalIgnoreCase))
        {
            return new ResourceValidationResult(false, safeName, "application/octet-stream", string.Empty, 0,
                $"File type '{ext}' is not permitted. Allowed types: {string.Join(", ", AllowedResourceExtensions)}.");
        }

        var contentType = ext.ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".csv" => "text/csv",
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".yaml" or ".yml" => "application/yaml",
            ".xml" => "application/xml",
            ".sql" => "application/sql",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };

        var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new ResourceValidationResult(true, safeName, contentType, checksum, 1, null);
    }

    public static async Task<ProjectValidationResult> ValidateProjectUploadAsync(
        OverrideDbContext dbContext,
        byte[] fileBytes,
        string? fileName,
        string? targetProjectId,
        CancellationToken cancellationToken)
    {
        if (ProjectMarkdownParser.IsMarkdownFileName(fileName))
        {
            var mdResult = ProjectMarkdownParser.Parse(fileBytes);
            if (!mdResult.IsValid || mdResult.CanonicalJson is null)
            {
                return new ProjectValidationResult(
                    Valid: false,
                    Errors: mdResult.Errors.Select(e => e.ToString()).ToList(),
                    Warnings: mdResult.Warnings.ToList(),
                    DuplicateWarnings: [],
                    Summary: null,
                    CanonicalJson: null);
            }

            var jsonBytes = Encoding.UTF8.GetBytes(mdResult.CanonicalJson);
            var jsonResult = await ValidateProjectJsonAsync(dbContext, jsonBytes, targetProjectId, cancellationToken);
            if (mdResult.Warnings.Count > 0)
            {
                var combinedWarnings = mdResult.Warnings.Concat(jsonResult.Warnings).ToList();
                return jsonResult with { Warnings = combinedWarnings };
            }
            return jsonResult;
        }

        return await ValidateProjectJsonAsync(dbContext, fileBytes, targetProjectId, cancellationToken);
    }

    public static async Task<ProjectValidationResult> ValidateProjectJsonAsync(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string? targetProjectId,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var duplicates = new List<DuplicateProjectWarning>();

        if (jsonBytes.Length == 0)
        {
            errors.Add("Project JSON file is empty.");
            return new ProjectValidationResult(false, errors, warnings, duplicates, null, null);
        }
        if (jsonBytes.Length > MaxProjectJsonBytes)
        {
            errors.Add($"Project JSON exceeds maximum allowed size of {MaxProjectJsonBytes / (1024 * 1024)} MB.");
            return new ProjectValidationResult(false, errors, warnings, duplicates, null, null);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(jsonBytes, LessonService.SafeJsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid JSON syntax: {ex.Message}");
            return new ProjectValidationResult(false, errors, warnings, duplicates, null, null);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add("Project JSON root must be an object.");
                return new ProjectValidationResult(false, errors, warnings, duplicates, null, null);
            }

            var schemaVersion = GetString(root, "schemaVersion");
            if (!string.Equals(schemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
            {
                errors.Add($"schemaVersion must be '{SupportedSchemaVersion}'.");
            }

            var title = RequireString(root, "title", "root", errors);
            var shortDescription = RequireString(root, "shortDescription", "root", errors);
            var difficulty = RequireString(root, "difficulty", "root", errors)?.ToLowerInvariant();
            if (difficulty is not null && !ProjectDifficulties.Allowed.Contains(difficulty))
            {
                errors.Add("difficulty must be 'beginner', 'intermediate', or 'advanced'.");
            }

            var estimatedHours = 0;
            if (!root.TryGetProperty("estimatedHours", out var estEl) || estEl.ValueKind != JsonValueKind.Number || !estEl.TryGetInt32(out estimatedHours) || estimatedHours < 1)
            {
                errors.Add("estimatedHours must be a positive integer (>= 1).");
            }

            var tags = ReadStringArray(root, "tags");
            var technologies = ReadStringArray(root, "technologies");
            var suggestedCategory = GetString(root, "category");

            // Objectives
            if (!root.TryGetProperty("objectives", out var objEl) || objEl.ValueKind != JsonValueKind.Array || objEl.GetArrayLength() == 0)
            {
                errors.Add("objectives must be a non-empty array of strings.");
            }

            // Cost guide / Zero-cost requirement
            var hasZeroCostPath = false;
            if (!root.TryGetProperty("costGuide", out var costEl) || costEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add("costGuide object is required and must document zero-cost implementation availability.");
            }
            else if (costEl.TryGetProperty("hasZeroCostPath", out var zcEl) && zcEl.ValueKind == JsonValueKind.True)
            {
                hasZeroCostPath = true;
            }
            else
            {
                errors.Add("costGuide.hasZeroCostPath must be true (every project must provide a zero-cost path).");
            }

            // Implementations (both dotnet & python are required)
            if (!root.TryGetProperty("implementations", out var implEl) || implEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add("implementations object is required with both 'dotnet' and 'python' entries.");
            }
            else
            {
                foreach (var lang in new[] { ProjectLanguages.DotNet, ProjectLanguages.Python })
                {
                    if (!implEl.TryGetProperty(lang, out var langEl) || langEl.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"implementations.{lang} is required.");
                    }
                    else
                    {
                        RequireString(langEl, "summary", $"implementations.{lang}", errors);
                    }
                }
            }

            // Prerequisites (mandatory collapsible section)
            var prereqGroupCount = 0;
            if (!root.TryGetProperty("prerequisites", out var prereqEl) || prereqEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add("prerequisites object is required with at least one prerequisite group in 'common'.");
            }
            else
            {
                foreach (var key in new[] { "common", "dotnet", "python" })
                {
                    if (prereqEl.TryGetProperty(key, out var groupArr) && groupArr.ValueKind == JsonValueKind.Array)
                    {
                        var gi = 0;
                        foreach (var grp in groupArr.EnumerateArray())
                        {
                            var gPath = $"prerequisites.{key}[{gi++}]";
                            if (grp.ValueKind != JsonValueKind.Object)
                            {
                                errors.Add($"{gPath} must be an object.");
                                continue;
                            }
                            prereqGroupCount++;
                            RequireString(grp, "id", gPath, errors);
                            RequireString(grp, "title", gPath, errors);
                            if (!grp.TryGetProperty("concepts", out var conceptsEl) || conceptsEl.ValueKind != JsonValueKind.Array || conceptsEl.GetArrayLength() == 0)
                            {
                                errors.Add($"{gPath}.concepts must be a non-empty array.");
                            }
                        }
                    }
                }
                if (prereqGroupCount == 0)
                {
                    errors.Add("prerequisites must contain at least one group.");
                }
            }

            // Milestones & Tasks
            var seenMilestoneIds = new HashSet<string>(StringComparer.Ordinal);
            var seenTaskIds = new HashSet<string>(StringComparer.Ordinal);
            var milestoneCount = 0;
            var taskCount = 0;

            if (!root.TryGetProperty("milestones", out var msEl) || msEl.ValueKind != JsonValueKind.Array || msEl.GetArrayLength() == 0)
            {
                errors.Add("milestones must be a non-empty array.");
            }
            else
            {
                var mi = 0;
                foreach (var m in msEl.EnumerateArray())
                {
                    var mPath = $"milestones[{mi++}]";
                    if (m.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{mPath} must be an object.");
                        continue;
                    }
                    milestoneCount++;
                    var mId = RequireString(m, "id", mPath, errors);
                    if (mId is not null && !seenMilestoneIds.Add(mId))
                    {
                        errors.Add($"Duplicate milestone id '{mId}'.");
                    }
                    RequireString(m, "title", mPath, errors);
                    var scope = GetString(m, "scope")?.ToLowerInvariant() ?? "common";
                    if (scope is not ("common" or "dotnet" or "python"))
                    {
                        errors.Add($"{mPath}.scope must be 'common', 'dotnet', or 'python'.");
                    }

                    if (!m.TryGetProperty("tasks", out var tasksEl) || tasksEl.ValueKind != JsonValueKind.Array || tasksEl.GetArrayLength() == 0)
                    {
                        errors.Add($"{mPath}.tasks must be a non-empty array.");
                        continue;
                    }

                    var ti = 0;
                    foreach (var t in tasksEl.EnumerateArray())
                    {
                        var tPath = $"{mPath}.tasks[{ti++}]";
                        if (t.ValueKind != JsonValueKind.Object)
                        {
                            errors.Add($"{tPath} must be an object.");
                            continue;
                        }
                        taskCount++;
                        var tId = RequireString(t, "id", tPath, errors);
                        if (tId is not null && !seenTaskIds.Add(tId))
                        {
                            errors.Add($"Duplicate task id '{tId}'.");
                        }
                        RequireString(t, "title", tPath, errors);

                        if (t.TryGetProperty("blocks", out var blkEl) && blkEl.ValueKind == JsonValueKind.Array)
                        {
                            var bi = 0;
                            foreach (var b in blkEl.EnumerateArray())
                            {
                                var bPath = $"{tPath}.blocks[{bi++}]";
                                if (b.ValueKind != JsonValueKind.Object)
                                {
                                    errors.Add($"{bPath} must be an object.");
                                    continue;
                                }
                                var bType = RequireString(b, "type", bPath, errors);
                                if (bType is not null && !AllowedBlockTypes.Contains(bType))
                                {
                                    errors.Add($"{bPath}.type '{bType}' is not supported. Allowed: {string.Join(", ", AllowedBlockTypes)}.");
                                }
                            }
                        }
                    }
                }
            }

            var canonicalJson = LessonService.CanonicalizeElement(root);
            var contentHash = LessonService.ComputeSha256Hex(canonicalJson);

            // Duplicate title detection
            if (title is not null)
            {
                var normTitle = NormalizeTitle(title);
                var existingProjects = await dbContext.Projects
                    .AsNoTracking()
                    .Where(p => !p.IsContentDeleted && (targetProjectId == null || p.Id != targetProjectId))
                    .Select(p => new { p.Id, p.Title, p.CategoryId })
                    .ToListAsync(cancellationToken);

                foreach (var p in existingProjects.Where(p => string.Equals(NormalizeTitle(p.Title), normTitle, StringComparison.Ordinal)).Take(5))
                {
                    duplicates.Add(new DuplicateProjectWarning(p.Id, p.Title, p.CategoryId));
                    warnings.Add($"An existing project titled '{p.Title}' ({p.Id}) already exists. To update it, use Update Existing Project mode.");
                }
            }

            var summary = title is not null && shortDescription is not null && difficulty is not null
                ? new ProjectValidationSummary(
                    Title: title,
                    ShortDescription: shortDescription,
                    SuggestedCategory: suggestedCategory,
                    Difficulty: difficulty,
                    EstimatedHours: estimatedHours,
                    Tags: tags,
                    Technologies: technologies,
                    HasZeroCostPath: hasZeroCostPath,
                    PrerequisiteGroupCount: prereqGroupCount,
                    MilestoneCount: milestoneCount,
                    TaskCount: taskCount,
                    ContentHash: contentHash)
                : null;

            return new ProjectValidationResult(
                Valid: errors.Count == 0,
                Errors: errors,
                Warnings: warnings,
                DuplicateWarnings: duplicates,
                Summary: summary,
                CanonicalJson: errors.Count == 0 ? canonicalJson : null);
        }
    }

    public static ProjectTaskIndex ExtractTasksForLanguage(string documentJson, string language)
    {
        var required = new List<ProjectTaskRef>();
        var optional = new List<ProjectTaskRef>();
        var all = new List<ProjectTaskRef>();
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (!doc.RootElement.TryGetProperty("milestones", out var msEl) || msEl.ValueKind != JsonValueKind.Array)
            {
                return new ProjectTaskIndex(required, optional, all);
            }

            foreach (var m in msEl.EnumerateArray())
            {
                var scope = GetString(m, "scope")?.ToLowerInvariant() ?? "common";
                if (scope != "common" && !string.Equals(scope, language, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var mId = GetString(m, "id") ?? string.Empty;
                var mTitle = GetString(m, "title") ?? string.Empty;

                if (!m.TryGetProperty("tasks", out var tasksEl) || tasksEl.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }
                foreach (var t in tasksEl.EnumerateArray())
                {
                    var tScope = GetString(t, "scope")?.ToLowerInvariant() ?? scope;
                    if (tScope != "common" && !string.Equals(tScope, language, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    var tId = GetString(t, "id") ?? string.Empty;
                    var tTitle = GetString(t, "title") ?? string.Empty;
                    var isOpt = t.TryGetProperty("optional", out var optEl) && optEl.ValueKind == JsonValueKind.True;
                    var taskRef = new ProjectTaskRef(mId, mTitle, tId, tTitle, isOpt);
                    all.Add(taskRef);
                    if (isOpt) optional.Add(taskRef);
                    else required.Add(taskRef);
                }
            }
        }
        catch
        {
            // Malformed JSON shouldn't crash progress views
        }
        return new ProjectTaskIndex(required, optional, all);
    }

    public static async Task<ProjectImportOutcome> ImportNewProjectAsync(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string sourceName,
        string categoryId,
        bool confirmDuplicate,
        Guid? importedByUserId,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateProjectJsonAsync(dbContext, jsonBytes, targetProjectId: null, cancellationToken);
        if (!validation.Valid || validation.Summary is null || validation.CanonicalJson is null)
        {
            return new ProjectImportOutcome(
                "Failed", null, null, null, validation.Summary?.Title,
                validation.Errors, validation.Warnings, "Project JSON validation failed.");
        }

        var summary = validation.Summary;
        await ImportLock.WaitAsync(cancellationToken);
        try
        {
            var category = await dbContext.ProjectCategories
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == categoryId, cancellationToken);
            if (category is null)
            {
                return new ProjectImportOutcome("Failed", null, null, null, summary.Title,
                    [$"Project category '{categoryId}' was not found."], validation.Warnings, "Invalid category.");
            }

            // Prevent exact duplicate content hash from double-submissions
            var identical = await dbContext.ProjectRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ContentHash == summary.ContentHash, cancellationToken);
            if (identical is not null)
            {
                return new ProjectImportOutcome("NoOp", identical.ProjectId, identical.Id, identical.Revision, identical.Title,
                    [], validation.Warnings, $"Identical project content already exists (Rev {identical.Revision}). No duplicate created.");
            }

            if (validation.DuplicateWarnings.Count > 0 && !confirmDuplicate)
            {
                return new ProjectImportOutcome("Conflict", null, null, null, summary.Title,
                    ["A project with a matching title already exists. Confirm intentional duplicate or use Update Existing Project."],
                    validation.Warnings, "Duplicate project title detected.");
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var tx = isRelational ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                var maxOrder = await dbContext.Projects
                    .AsNoTracking()
                    .Select(p => (int?)p.DisplayOrder)
                    .MaxAsync(cancellationToken) ?? 0;

                var now = DateTimeOffset.UtcNow;
                var projectId = GenerateProjectId();
                var project = new Project
                {
                    Id = projectId,
                    CategoryId = category.Id,
                    Title = summary.Title.Length > 300 ? summary.Title[..300] : summary.Title,
                    Slug = ToSlug(summary.Title),
                    ShortDescription = summary.ShortDescription.Length > 1000 ? summary.ShortDescription[..1000] : summary.ShortDescription,
                    Difficulty = summary.Difficulty,
                    EstimatedHours = summary.EstimatedHours,
                    TagsJson = SerializeStringArray(summary.Tags),
                    TechnologiesJson = SerializeStringArray(summary.Technologies),
                    HasZeroCostPath = summary.HasZeroCostPath,
                    DisplayOrder = maxOrder + 1,
                    IsArchived = false,
                    IsContentDeleted = false,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };

                var revision = new ProjectRevision
                {
                    Id = Guid.NewGuid(),
                    ProjectId = projectId,
                    Revision = 1,
                    Title = project.Title,
                    SchemaVersion = SupportedSchemaVersion,
                    Status = ProjectStatuses.Draft,
                    IsActivePublished = false,
                    DocumentJson = validation.CanonicalJson,
                    ContentHash = summary.ContentHash,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };

                dbContext.Projects.Add(project);
                dbContext.ProjectRevisions.Add(revision);
                await dbContext.SaveChangesAsync(cancellationToken);
                if (tx is not null) await tx.CommitAsync(cancellationToken);

                return new ProjectImportOutcome("Succeeded", projectId, revision.Id, 1, project.Title,
                    [], validation.Warnings, $"Created project '{project.Title}' (Draft Rev 1). Source code ZIPs are optional; you can publish when ready.");
            }
            catch
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }
        finally
        {
            ImportLock.Release();
        }
    }

    public static async Task<ProjectImportOutcome> ImportProjectRevisionAsync(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string targetProjectId,
        CancellationToken cancellationToken)
    {
        await ImportLock.WaitAsync(cancellationToken);
        try
        {
            var project = await dbContext.Projects
                .FirstOrDefaultAsync(p => p.Id == targetProjectId, cancellationToken);
            if (project is null)
            {
                return new ProjectImportOutcome("Failed", targetProjectId, null, null, null,
                    [$"Target project '{targetProjectId}' was not found. Updating never creates a new project."], [], "Target project not found.");
            }

            var validation = await ValidateProjectJsonAsync(dbContext, jsonBytes, targetProjectId, cancellationToken);
            if (!validation.Valid || validation.Summary is null || validation.CanonicalJson is null)
            {
                return new ProjectImportOutcome("Failed", targetProjectId, null, null, project.Title,
                    validation.Errors, validation.Warnings, "Project JSON validation failed.");
            }

            var summary = validation.Summary;
            var isRelational = dbContext.Database.IsRelational();
            await using var tx = isRelational ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
            try
            {
                var existing = await dbContext.ProjectRevisions
                    .AsNoTracking()
                    .Where(r => r.ProjectId == targetProjectId)
                    .Select(r => new { r.Id, r.Revision, r.ContentHash })
                    .ToListAsync(cancellationToken);

                var identical = existing.FirstOrDefault(r => string.Equals(r.ContentHash, summary.ContentHash, StringComparison.Ordinal));
                if (identical is not null)
                {
                    if (tx is not null) await tx.CommitAsync(cancellationToken);
                    return new ProjectImportOutcome("NoOp", targetProjectId, identical.Id, identical.Revision, project.Title,
                        [], validation.Warnings, $"Identical content already exists on Revision {identical.Revision} (no-op).");
                }

                var nextRev = existing.Count > 0 ? existing.Max(r => r.Revision) + 1 : 1;
                var now = DateTimeOffset.UtcNow;

                var revision = new ProjectRevision
                {
                    Id = Guid.NewGuid(),
                    ProjectId = targetProjectId,
                    Revision = nextRev,
                    Title = summary.Title.Length > 300 ? summary.Title[..300] : summary.Title,
                    SchemaVersion = SupportedSchemaVersion,
                    Status = ProjectStatuses.Draft,
                    IsActivePublished = false,
                    DocumentJson = validation.CanonicalJson,
                    ContentHash = summary.ContentHash,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };

                project.Title = revision.Title;
                project.ShortDescription = summary.ShortDescription.Length > 1000 ? summary.ShortDescription[..1000] : summary.ShortDescription;
                project.Difficulty = summary.Difficulty;
                project.EstimatedHours = summary.EstimatedHours;
                project.TagsJson = SerializeStringArray(summary.Tags);
                project.TechnologiesJson = SerializeStringArray(summary.Technologies);
                project.HasZeroCostPath = summary.HasZeroCostPath;
                if (project.IsContentDeleted)
                {
                    project.IsContentDeleted = false;
                    project.ContentDeletedAtUtc = null;
                }
                project.UpdatedAtUtc = now;

                dbContext.ProjectRevisions.Add(revision);
                await dbContext.SaveChangesAsync(cancellationToken);
                if (tx is not null) await tx.CommitAsync(cancellationToken);

                return new ProjectImportOutcome("Succeeded", targetProjectId, revision.Id, nextRev, project.Title,
                    [], validation.Warnings, $"Created Draft Revision {nextRev} for project '{project.Title}'.");
            }
            catch
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                throw;
            }
        }
        finally
        {
            ImportLock.Release();
        }
    }

    /// <summary>
    /// Safely removes canonical JSON and unreferenced packages/blobs from superseded AI Project Lab revisions
    /// while retaining metadata rows, active published content, unpublished replacement drafts, and shared blobs.
    /// Idempotent and repeatable.
    /// </summary>
    public static async Task<SupersededProjectPayloadCleanupResult> PurgeSupersededProjectPayloadsAsync(
        OverrideDbContext dbContext,
        string? projectId,
        CancellationToken cancellationToken,
        bool useExistingTransaction = false)
    {
        var supersededQuery = dbContext.ProjectRevisions
            .Where(r => !r.IsActivePublished && r.Status == ProjectStatuses.Published && !r.PayloadPurged);

        if (!string.IsNullOrWhiteSpace(projectId))
        {
            var pid = projectId.Trim();
            supersededQuery = supersededQuery.Where(r => r.ProjectId == pid);
        }

        var superseded = await supersededQuery.ToListAsync(cancellationToken);

        var preservedActiveCount = await dbContext.ProjectRevisions.AsNoTracking()
            .CountAsync(r => r.IsActivePublished && (projectId == null || r.ProjectId == projectId), cancellationToken);
        var preservedDraftCount = await dbContext.ProjectRevisions.AsNoTracking()
            .CountAsync(r => r.Status == ProjectStatuses.Draft && !r.IsActivePublished && !r.PayloadPurged && (projectId == null || r.ProjectId == projectId), cancellationToken);

        if (superseded.Count == 0)
        {
            return new SupersededProjectPayloadCleanupResult(0, 0, 0, 0, preservedActiveCount, preservedDraftCount);
        }

        var isRelational = !useExistingTransaction && dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var supersededIds = superseded.Select(r => r.Id).ToHashSet();

            // Checksums still referenced by any active published or unpublished draft revision across all projects
            var keptRevisionIds = await dbContext.ProjectRevisions.AsNoTracking()
                .Where(r => (r.IsActivePublished || (r.Status == ProjectStatuses.Draft && !r.PayloadPurged))
                            && !supersededIds.Contains(r.Id))
                .Select(r => r.Id)
                .ToListAsync(cancellationToken);

            var keptChecksums = (await dbContext.ProjectPackages.AsNoTracking()
                .Where(p => keptRevisionIds.Contains(p.ProjectRevisionId))
                .Select(p => p.Sha256Checksum)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var obsoletePackages = await dbContext.ProjectPackages
                .Include(p => p.Blob)
                .Where(p => supersededIds.Contains(p.ProjectRevisionId))
                .ToListAsync(cancellationToken);

            long logicalBytesRemoved = 0;
            var purgedPackageCount = 0;

            foreach (var pkg in obsoletePackages)
            {
                if (!string.IsNullOrEmpty(pkg.Sha256Checksum) && keptChecksums.Contains(pkg.Sha256Checksum))
                {
                    // Blob checksum is still referenced by an active or draft revision; leave blob intact and skip deleting if shared.
                    continue;
                }

                if (pkg.Blob is not null)
                {
                    logicalBytesRemoved += pkg.Blob.ContentBytes.LongLength;
                    dbContext.ProjectPackageBlobs.Remove(pkg.Blob);
                }
                else
                {
                    logicalBytesRemoved += pkg.SizeBytes;
                }

                dbContext.ProjectPackages.Remove(pkg);
                purgedPackageCount++;
            }

            var now = DateTimeOffset.UtcNow;
            var affectedProjects = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rev in superseded)
            {
                if (!string.IsNullOrEmpty(rev.DocumentJson) && rev.DocumentJson != "{}")
                {
                    logicalBytesRemoved += System.Text.Encoding.UTF8.GetByteCount(rev.DocumentJson);
                }
                rev.DocumentJson = "{}";
                rev.PayloadPurged = true;
                rev.PayloadPurgedAtUtc = now;
                rev.UpdatedAtUtc = now;
                affectedProjects.Add(rev.ProjectId);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new SupersededProjectPayloadCleanupResult(
                PurgedRevisionCount: superseded.Count,
                PurgedPackageCount: purgedPackageCount,
                LogicalBytesRemoved: logicalBytesRemoved,
                AffectedProjectCount: affectedProjects.Count,
                PreservedActiveCount: preservedActiveCount,
                PreservedDraftCount: preservedDraftCount);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }
            throw;
        }
    }

    private static string? GetString(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val) || val.ValueKind != JsonValueKind.String) return null;
        var s = val.GetString()?.Trim();
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    private static string? RequireString(JsonElement el, string prop, string path, List<string> errors)
    {
        var s = GetString(el, prop);
        if (s is null)
        {
            errors.Add($"{path}.{prop} must be a non-empty string.");
        }
        return s;
    }

    private static string[] ReadStringArray(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var val) || val.ValueKind != JsonValueKind.Array) return [];
        return val.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()?.Trim() ?? string.Empty)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

public sealed record ZipValidationResult(bool Valid, string SafeFileName, string Sha256Checksum, int EntryCount, string? Error);
public sealed record ResourceValidationResult(bool Valid, string SafeFileName, string ContentType, string Sha256Checksum, int EntryCount, string? Error);
public sealed record DuplicateProjectWarning(string ProjectId, string Title, string CategoryId);

public sealed record ProjectValidationSummary(
    string Title,
    string ShortDescription,
    string? SuggestedCategory,
    string Difficulty,
    int EstimatedHours,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Technologies,
    bool HasZeroCostPath,
    int PrerequisiteGroupCount,
    int MilestoneCount,
    int TaskCount,
    string ContentHash);

public sealed record ProjectValidationResult(
    bool Valid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<DuplicateProjectWarning> DuplicateWarnings,
    ProjectValidationSummary? Summary,
    string? CanonicalJson);

public sealed record ProjectImportOutcome(
    string Status,
    string? ProjectId,
    Guid? RevisionId,
    int? Revision,
    string? Title,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    string Message);

public sealed record ProjectTaskRef(string MilestoneId, string MilestoneTitle, string TaskId, string TaskTitle, bool Optional);
public sealed record ProjectTaskIndex(
    IReadOnlyList<ProjectTaskRef> RequiredTasks,
    IReadOnlyList<ProjectTaskRef> OptionalTasks,
    IReadOnlyList<ProjectTaskRef> AllTasks);

public sealed record SupersededProjectPayloadCleanupResult(
    int PurgedRevisionCount,
    int PurgedPackageCount,
    long LogicalBytesRemoved,
    int AffectedProjectCount,
    int PreservedActiveCount,
    int PreservedDraftCount);
