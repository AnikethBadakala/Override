using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.Lessons;

public static partial class LessonService
{
    public const long MaxLessonBytes = 5 * 1024 * 1024; // 5 MB safety limit per lesson file
    public const int MaxBatchFiles = 20;
    public const string SupportedSchemaVersion = "1.0";
    public const string SupportedSchemaVersionV2 = "2.0";

    internal static readonly JsonDocumentOptions SafeJsonOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 32
    };

    private static readonly HashSet<string> AllowedRootKeys = new(StringComparer.Ordinal)
    {
        "schemaVersion", "topicId", "title", "revision", "tags",
        "prerequisiteIds", "coveredSubtopicIds", "sources", "levels"
    };

    internal static readonly HashSet<string> AllowedLevels = new(StringComparer.Ordinal)
    {
        "beginner", "intermediate", "advanced"
    };

    internal static readonly HashSet<string> AllowedSectionKinds = new(StringComparer.Ordinal)
    {
        "what", "why", "how", "examples", "deep-dive",
        "common-mistakes", "practice", "interview", "summary"
    };

    internal static readonly HashSet<string> AllowedSimulations = new(StringComparer.Ordinal)
    {
        "cap-partition-v1"
    };

    [GeneratedRegex("^OVR-[A-F0-9]{16}$", RegexOptions.CultureInvariant)]
    private static partial Regex OvrIdRegex();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._/-]{0,198}$", RegexOptions.CultureInvariant)]
    internal static partial Regex AssetKeyRegex();

    /// <summary>
    /// Validates a lesson JSON payload strictly against Content Schema V1.0 and database semantics.
    /// Never executes scripts or HTML.
    /// </summary>
    public static async Task<LessonValidationResult> ValidateAsync(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (jsonBytes.Length == 0)
        {
            errors.Add("Lesson JSON file is empty.");
            return InvalidResult(errors, warnings);
        }

        if (jsonBytes.Length > MaxLessonBytes)
        {
            errors.Add($"Lesson JSON exceeds maximum allowed size of {MaxLessonBytes / (1024 * 1024)} MB.");
            return InvalidResult(errors, warnings);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(jsonBytes, SafeJsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid JSON syntax: {ex.Message}");
            return InvalidResult(errors, warnings);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add("Lesson root must be a JSON object.");
                return InvalidResult(errors, warnings);
            }

            ValidateExactKeys(root, AllowedRootKeys, "root", errors);

            var schemaVersion = RequireNonEmptyString(root, "schemaVersion", "root", errors);
            if (schemaVersion is not null && !string.Equals(schemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
            {
                errors.Add($"Unsupported schemaVersion '{schemaVersion}'. Expected '{SupportedSchemaVersion}'.");
            }

            var topicId = RequireNonEmptyString(root, "topicId", "root", errors);
            if (topicId is not null && !OvrIdRegex().IsMatch(topicId))
            {
                errors.Add($"topicId '{topicId}' must match ^OVR-[A-F0-9]{{16}}$.");
            }

            var title = RequireNonEmptyString(root, "title", "root", errors);
            var revision = RequireInt(root, "revision", "root", min: 1, max: null, errors);

            ValidateStringArray(root, "tags", "root", minItems: 0, pattern: null, errors);
            var prerequisiteIds = ValidateStringArray(root, "prerequisiteIds", "root", minItems: 0, OvrIdRegex(), errors);
            var coveredSubtopicIds = ValidateStringArray(root, "coveredSubtopicIds", "root", minItems: 0, OvrIdRegex(), errors);

            // sources
            if (TryGetArray(root, "sources", "root", minItems: 1, maxItems: null, errors, out var sourcesEl))
            {
                var idx = 0;
                foreach (var src in sourcesEl.EnumerateArray())
                {
                    var path = $"sources[{idx++}]";
                    if (src.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{path} must be an object.");
                        continue;
                    }
                    ValidateExactKeys(src, ["name", "locator"], path, errors);
                    RequireNonEmptyString(src, "name", path, errors);
                    RequireNonEmptyString(src, "locator", path, errors);
                }
            }

            // levels
            var seenLevels = new HashSet<string>(StringComparer.Ordinal);
            var seenSectionIds = new HashSet<string>(StringComparer.Ordinal);
            var seenBlockIds = new HashSet<string>(StringComparer.Ordinal);
            var seenQuestionIds = new HashSet<string>(StringComparer.Ordinal);
            var assetKeys = new List<string>();
            var sectionCount = 0;
            var blockCount = 0;
            var questionCount = 0;

            if (TryGetArray(root, "levels", "root", minItems: 1, maxItems: 3, errors, out var levelsEl))
            {
                var levelIdx = 0;
                foreach (var levelEl in levelsEl.EnumerateArray())
                {
                    var levelPath = $"levels[{levelIdx++}]";
                    if (levelEl.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{levelPath} must be an object.");
                        continue;
                    }

                    ValidateExactKeys(
                        levelEl,
                        ["level", "objectives", "estimatedMinutes", "sections", "assessment"],
                        levelPath,
                        errors);

                    var levelName = RequireNonEmptyString(levelEl, "level", levelPath, errors);
                    if (levelName is not null)
                    {
                        if (!AllowedLevels.Contains(levelName))
                        {
                            errors.Add($"{levelPath}.level '{levelName}' must be beginner, intermediate, or advanced.");
                        }
                        else if (!seenLevels.Add(levelName))
                        {
                            errors.Add($"Duplicate difficulty level '{levelName}' within lesson.");
                        }
                    }

                    ValidateStringArray(levelEl, "objectives", levelPath, minItems: 1, pattern: null, errors);
                    RequireInt(levelEl, "estimatedMinutes", levelPath, min: 1, max: null, errors);

                    if (TryGetArray(levelEl, "sections", levelPath, minItems: 1, maxItems: null, errors, out var sectionsEl))
                    {
                        var secIdx = 0;
                        foreach (var secEl in sectionsEl.EnumerateArray())
                        {
                            var secPath = $"{levelPath}.sections[{secIdx++}]";
                            if (secEl.ValueKind != JsonValueKind.Object)
                            {
                                errors.Add($"{secPath} must be an object.");
                                continue;
                            }

                            sectionCount++;
                            ValidateExactKeys(secEl, ["id", "kind", "title", "blocks"], secPath, errors);

                            var secId = RequireNonEmptyString(secEl, "id", secPath, errors);
                            if (secId is not null && !seenSectionIds.Add(secId))
                            {
                                errors.Add($"Duplicate section id '{secId}' within lesson.");
                            }

                            var kind = RequireNonEmptyString(secEl, "kind", secPath, errors);
                            if (kind is not null && !AllowedSectionKinds.Contains(kind))
                            {
                                errors.Add($"{secPath}.kind '{kind}' is not supported.");
                            }

                            RequireNonEmptyString(secEl, "title", secPath, errors);

                            if (TryGetArray(secEl, "blocks", secPath, minItems: 1, maxItems: null, errors, out var blocksEl))
                            {
                                var blkIdx = 0;
                                foreach (var blkEl in blocksEl.EnumerateArray())
                                {
                                    var blkPath = $"{secPath}.blocks[{blkIdx++}]";
                                    blockCount++;
                                    ValidateBlock(
                                        blkEl,
                                        blkPath,
                                        seenBlockIds,
                                        seenQuestionIds,
                                        assetKeys,
                                        errors);
                                }
                            }
                        }
                    }

                    // Mandatory assessment
                    if (!levelEl.TryGetProperty("assessment", out var assessmentEl)
                        || assessmentEl.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{levelPath}.assessment must be an object.");
                    }
                    else
                    {
                        var assessPath = $"{levelPath}.assessment";
                        ValidateExactKeys(assessmentEl, ["passPercent", "questions"], assessPath, errors);
                        RequireInt(assessmentEl, "passPercent", assessPath, min: 1, max: 100, errors);

                        if (TryGetArray(assessmentEl, "questions", assessPath, minItems: 3, maxItems: null, errors, out var questionsEl))
                        {
                            var qIdx = 0;
                            foreach (var qEl in questionsEl.EnumerateArray())
                            {
                                questionCount++;
                                ValidateQuestion(qEl, $"{assessPath}.questions[{qIdx++}]", seenQuestionIds, errors);
                            }
                        }
                    }
                }
            }

            // Semantic checks against database catalog & assets
            var duplicateRevisionConflict = false;
            var identicalRevisionExists = false;
            var canonicalJson = CanonicalizeElement(root);
            var contentHash = ComputeSha256Hex(canonicalJson);

            if (topicId is not null && OvrIdRegex().IsMatch(topicId))
            {
                var topicNode = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == topicId, cancellationToken);

                if (topicNode is null)
                {
                    errors.Add($"Catalog topic '{topicId}' does not exist.");
                }
                else
                {
                    if (!string.Equals(topicNode.NodeType, CatalogNodeTypes.Topic, StringComparison.Ordinal))
                    {
                        errors.Add($"Catalog node '{topicId}' is of type '{topicNode.NodeType}'; lessons can only target Topic nodes.");
                    }

                    if (title is not null && !string.Equals(topicNode.Name, title, StringComparison.Ordinal))
                    {
                        errors.Add($"Lesson title '{title}' does not match catalog topic title '{topicNode.Name}' exactly.");
                    }
                }

                // Check prerequisite references
                if (prerequisiteIds.Count > 0)
                {
                    var distinctPrereqs = prerequisiteIds.Distinct(StringComparer.Ordinal).ToList();
                    var existingPrereqs = await dbContext.CatalogNodes
                        .AsNoTracking()
                        .Where(n => distinctPrereqs.Contains(n.Id) && n.NodeType != CatalogNodeTypes.SourceRecord)
                        .Select(n => n.Id)
                        .ToListAsync(cancellationToken);

                    var existingSet = existingPrereqs.ToHashSet(StringComparer.Ordinal);
                    foreach (var pId in distinctPrereqs)
                    {
                        if (string.Equals(pId, topicId, StringComparison.Ordinal))
                        {
                            errors.Add($"Lesson cannot reference its own topicId '{topicId}' as a prerequisite.");
                        }
                        else if (!existingSet.Contains(pId))
                        {
                            errors.Add($"Prerequisite catalog ID '{pId}' does not exist.");
                        }
                    }
                }

                // Check covered subtopic references
                if (coveredSubtopicIds.Count > 0)
                {
                    var distinctSubs = coveredSubtopicIds.Distinct(StringComparer.Ordinal).ToList();
                    var dbSubs = await dbContext.CatalogNodes
                        .AsNoTracking()
                        .Where(n => distinctSubs.Contains(n.Id))
                        .Select(n => new { n.Id, n.NodeType, n.ParentId })
                        .ToListAsync(cancellationToken);

                    var byId = dbSubs.ToDictionary(x => x.Id, StringComparer.Ordinal);
                    foreach (var subId in distinctSubs)
                    {
                        if (!byId.TryGetValue(subId, out var sub))
                        {
                            errors.Add($"Covered subtopic ID '{subId}' does not exist in catalog.");
                        }
                        else if (!string.Equals(sub.NodeType, CatalogNodeTypes.Subtopic, StringComparison.Ordinal))
                        {
                            errors.Add($"Covered ID '{subId}' is of type '{sub.NodeType}', expected 'Subtopic'.");
                        }
                        else if (!string.Equals(sub.ParentId, topicId, StringComparison.Ordinal))
                        {
                            errors.Add($"Covered subtopic '{subId}' does not belong to topic '{topicId}'.");
                        }
                    }
                }

                // Check existing (topicId, revision)
                if (revision.HasValue)
                {
                    var existingLesson = await dbContext.Lessons
                        .AsNoTracking()
                        .FirstOrDefaultAsync(l => l.TopicId == topicId && l.Revision == revision.Value, cancellationToken);

                    if (existingLesson is not null)
                    {
                        if (string.Equals(existingLesson.ContentHash, contentHash, StringComparison.Ordinal))
                        {
                            identicalRevisionExists = true;
                            warnings.Add($"Revision {revision.Value} already exists with identical content. Import will be a no-op.");
                        }
                        else
                        {
                            duplicateRevisionConflict = true;
                            errors.Add($"Revision {revision.Value} for topic '{topicId}' already exists with different content. Increment revision to import changes.");
                        }
                    }
                }
            }

            // Asset key existence check (PDF blocks)
            if (assetKeys.Count > 0)
            {
                var distinctAssets = assetKeys.Distinct(StringComparer.Ordinal).ToList();
                var existingAssets = await dbContext.LessonAssets
                    .AsNoTracking()
                    .Where(a => distinctAssets.Contains(a.AssetKey))
                    .Select(a => a.AssetKey)
                    .ToListAsync(cancellationToken);

                var existingAssetSet = existingAssets.ToHashSet(StringComparer.Ordinal);
                foreach (var key in distinctAssets)
                {
                    if (!existingAssetSet.Contains(key))
                    {
                        warnings.Add($"PDF asset key '{key}' is not yet uploaded to storage. A placeholder will be displayed until Supabase Storage is integrated.");
                    }
                }
            }

            var summary = topicId is not null && title is not null && revision.HasValue
                ? new LessonValidationSummary(
                    TopicId: topicId,
                    Title: title,
                    Revision: revision.Value,
                    SchemaVersion: schemaVersion ?? string.Empty,
                    LevelCount: seenLevels.Count,
                    SectionCount: sectionCount,
                    BlockCount: blockCount,
                    QuestionCount: questionCount,
                    CoveredSubtopicCount: coveredSubtopicIds.Count,
                    ContentHash: contentHash,
                    IdenticalRevisionExists: identicalRevisionExists,
                    DuplicateRevisionConflict: duplicateRevisionConflict)
                : null;

            return new LessonValidationResult(
                Valid: errors.Count == 0,
                Errors: errors,
                Warnings: warnings,
                Summary: summary,
                CanonicalJson: errors.Count == 0 ? canonicalJson : null);
        }
    }

    public static async Task<LessonImportOutcome> ImportAsDraftAsync(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string sourceName,
        Guid? importedByUserId,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var safeSourceName = string.IsNullOrWhiteSpace(sourceName) ? "lesson.json" : sourceName.Trim();
        if (safeSourceName.Length > 300)
        {
            safeSourceName = safeSourceName[..300];
        }

        var validation = await ValidateAsync(dbContext, jsonBytes, cancellationToken);

        if (!validation.Valid || validation.Summary is null || validation.CanonicalJson is null)
        {
            var isConflict = validation.Summary?.DuplicateRevisionConflict == true;
            var status = isConflict ? ImportStatuses.Conflict : ImportStatuses.Failed;

            await RecordLessonHistoryAsync(
                dbContext,
                safeSourceName,
                validation.Summary?.ContentHash,
                importedByUserId,
                status,
                recordsProcessed: 0,
                recordsFailed: Math.Max(1, validation.Errors.Count),
                new { errors = validation.Errors, warnings = validation.Warnings, topicId = validation.Summary?.TopicId, revision = validation.Summary?.Revision },
                startedAt,
                cancellationToken);

            return new LessonImportOutcome(
                FileName: safeSourceName,
                Status: status,
                LessonId: null,
                TopicId: validation.Summary?.TopicId,
                Title: validation.Summary?.Title,
                Revision: validation.Summary?.Revision,
                ContentHash: validation.Summary?.ContentHash,
                Errors: validation.Errors,
                Warnings: validation.Warnings,
                Message: isConflict
                    ? "Conflicting content for an existing topic revision."
                    : "Lesson validation failed. Not imported.");
        }

        var summary = validation.Summary;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var existing = await dbContext.Lessons
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.TopicId == summary.TopicId && l.Revision == summary.Revision, cancellationToken);

            if (existing is not null)
            {
                if (string.Equals(existing.ContentHash, summary.ContentHash, StringComparison.Ordinal))
                {
                    if (transaction is not null)
                    {
                        await transaction.CommitAsync(cancellationToken);
                    }

                    await RecordLessonHistoryAsync(
                        dbContext,
                        safeSourceName,
                        summary.ContentHash,
                        importedByUserId,
                        ImportStatuses.NoOp,
                        recordsProcessed: 1,
                        recordsFailed: 0,
                        new { note = "Identical lesson revision already exists.", topicId = summary.TopicId, revision = summary.Revision },
                        startedAt,
                        cancellationToken);

                    return new LessonImportOutcome(
                        FileName: safeSourceName,
                        Status: ImportStatuses.NoOp,
                        LessonId: existing.Id,
                        TopicId: existing.TopicId,
                        Title: existing.Title,
                        Revision: existing.Revision,
                        ContentHash: existing.ContentHash,
                        Errors: [],
                        Warnings: validation.Warnings,
                        Message: $"Revision {existing.Revision} already exists with identical content (no-op).");
                }

                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                var conflictError = $"Revision {summary.Revision} for topic '{summary.TopicId}' already exists with different content.";
                await RecordLessonHistoryAsync(
                    dbContext,
                    safeSourceName,
                    summary.ContentHash,
                    importedByUserId,
                    ImportStatuses.Conflict,
                    recordsProcessed: 0,
                    recordsFailed: 1,
                    new { errors = new[] { conflictError }, topicId = summary.TopicId, revision = summary.Revision },
                    startedAt,
                    cancellationToken);

                return new LessonImportOutcome(
                    FileName: safeSourceName,
                    Status: ImportStatuses.Conflict,
                    LessonId: null,
                    TopicId: summary.TopicId,
                    Title: summary.Title,
                    Revision: summary.Revision,
                    ContentHash: summary.ContentHash,
                    Errors: [conflictError],
                    Warnings: validation.Warnings,
                    Message: conflictError);
            }

            var now = DateTimeOffset.UtcNow;
            var lesson = new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = summary.TopicId,
                Revision = summary.Revision,
                Title = summary.Title,
                SchemaVersion = summary.SchemaVersion,
                Status = LessonStatuses.Draft,
                IsActivePublished = false,
                DocumentJson = validation.CanonicalJson,
                ContentHash = summary.ContentHash,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.Lessons.Add(lesson);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            await RecordLessonHistoryAsync(
                dbContext,
                safeSourceName,
                summary.ContentHash,
                importedByUserId,
                ImportStatuses.Succeeded,
                recordsProcessed: 1,
                recordsFailed: 0,
                new { lessonId = lesson.Id, topicId = lesson.TopicId, revision = lesson.Revision, status = lesson.Status, warnings = validation.Warnings },
                startedAt,
                cancellationToken);

            return new LessonImportOutcome(
                FileName: safeSourceName,
                Status: ImportStatuses.Succeeded,
                LessonId: lesson.Id,
                TopicId: lesson.TopicId,
                Title: lesson.Title,
                Revision: lesson.Revision,
                ContentHash: lesson.ContentHash,
                Errors: [],
                Warnings: validation.Warnings,
                Message: $"Saved '{lesson.Title}' (Rev {lesson.Revision}) as Draft.");
        }
        catch (Exception ex)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            dbContext.ChangeTracker.Clear();

            var safeError = $"Database error while importing lesson ({ex.GetType().Name}). Transaction rolled back.";
            await RecordLessonHistoryAsync(
                dbContext,
                safeSourceName,
                summary.ContentHash,
                importedByUserId,
                ImportStatuses.Failed,
                recordsProcessed: 0,
                recordsFailed: 1,
                new { errors = new[] { safeError }, topicId = summary.TopicId, revision = summary.Revision },
                startedAt,
                cancellationToken);

            return new LessonImportOutcome(
                FileName: safeSourceName,
                Status: ImportStatuses.Failed,
                LessonId: null,
                TopicId: summary.TopicId,
                Title: summary.Title,
                Revision: summary.Revision,
                ContentHash: summary.ContentHash,
                Errors: [safeError],
                Warnings: validation.Warnings,
                Message: safeError);
        }
    }

    /// <summary>
    /// Atomically publishes a lesson revision and marks any previously active published revision
    /// for the same topic as inactive while preserving its row and historical assessment references.
    /// </summary>
    public static async Task<Lesson?> PublishAsync(
        OverrideDbContext dbContext,
        Guid lessonId,
        Guid adminUserId,
        CancellationToken cancellationToken)
    {
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var lesson = await dbContext.Lessons
                .FirstOrDefaultAsync(l => l.Id == lessonId, cancellationToken);

            if (lesson is null)
            {
                return null;
            }

            var currentlyActive = await dbContext.Lessons
                .Where(l => l.TopicId == lesson.TopicId && l.IsActivePublished && l.Id != lesson.Id)
                .ToListAsync(cancellationToken);

            var now = DateTimeOffset.UtcNow;

            if (currentlyActive.Count > 0)
            {
                var supersededIds = currentlyActive.Select(x => x.Id).ToList();
                var titleMap = currentlyActive.ToDictionary(x => x.Id, x => x.Title);

                // Snapshot historical lesson title on any assessment attempts referencing superseded revisions
                // before purging their educational content payloads.
                var attemptsToSnapshot = await dbContext.AssessmentAttempts
                    .Where(a => a.LessonId != null && supersededIds.Contains(a.LessonId.Value)
                                && (a.HistoricalLessonTitle == null || a.HistoricalLessonTitle == ""))
                    .ToListAsync(cancellationToken);
                foreach (var attempt in attemptsToSnapshot)
                {
                    if (attempt.LessonId.HasValue && titleMap.TryGetValue(attempt.LessonId.Value, out var t))
                    {
                        attempt.HistoricalLessonTitle = t;
                    }
                }

                foreach (var prev in currentlyActive)
                {
                    prev.IsActivePublished = false;
                    // Retain metadata row only; remove superseded educational JSON payload.
                    prev.DocumentJson = "{}";
                    prev.PayloadPurged = true;
                    prev.PayloadPurgedAtUtc = now;
                    prev.UpdatedAtUtc = now;
                }

                // Flush deactivation first so PostgreSQL's unique partial index never collides mid-update.
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            lesson.Status = LessonStatuses.Published;
            lesson.IsActivePublished = true;
            lesson.PayloadPurged = false;
            lesson.PayloadPurgedAtUtc = null;
            lesson.PublishedByUserId = adminUserId;
            lesson.PublishedAtUtc = now;
            lesson.UpdatedAtUtc = now;

            // Ensure the topic and its owning category/collection are marked active in the Knowledge Library.
            var topicNode = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == lesson.TopicId, cancellationToken);
            if (topicNode is not null)
            {
                topicNode.IsActiveLibrary = true;
                topicNode.IsArchived = false;
                topicNode.UpdatedAtUtc = now;

                if (!string.IsNullOrEmpty(topicNode.ParentId))
                {
                    var parentNode = await dbContext.CatalogNodes
                        .FirstOrDefaultAsync(n => n.Id == topicNode.ParentId, cancellationToken);
                    if (parentNode is not null)
                    {
                        parentNode.IsActiveLibrary = true;
                        parentNode.IsArchived = false;
                        parentNode.UpdatedAtUtc = now;

                        if (!string.IsNullOrEmpty(parentNode.ParentId)
                            && !string.Equals(parentNode.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal))
                        {
                            var grandParent = await dbContext.CatalogNodes
                                .FirstOrDefaultAsync(n => n.Id == parentNode.ParentId, cancellationToken);
                            if (grandParent is not null
                                && string.Equals(grandParent.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal))
                            {
                                grandParent.IsActiveLibrary = true;
                                grandParent.IsArchived = false;
                                grandParent.UpdatedAtUtc = now;
                                if (string.IsNullOrEmpty(topicNode.CategoryId))
                                {
                                    topicNode.CategoryId = grandParent.Id;
                                }
                            }
                        }
                        else if (string.Equals(parentNode.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal)
                                 && string.IsNullOrEmpty(topicNode.CategoryId))
                        {
                            topicNode.CategoryId = parentNode.Id;
                        }
                    }
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            // Synchronize full-content search index for this topic with the newly published revision.
            await Override.Api.Search.SearchService.SyncTopicAsync(dbContext, lesson.TopicId, cancellationToken, saveChanges: true);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return lesson;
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

    /// <summary>
    /// Safely removes educational content payloads from superseded Knowledge Library revisions
    /// while retaining metadata rows, active published content, unpublished replacement drafts,
    /// and all learner/assessment foreign-key references.
    /// Idempotent and repeatable.
    /// </summary>
    public static async Task<SupersededPayloadCleanupResult> PurgeSupersededPayloadsAsync(
        OverrideDbContext dbContext,
        string? topicId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Lessons
            .Where(l => !l.IsActivePublished && l.Status == LessonStatuses.Published && !l.PayloadPurged);

        if (!string.IsNullOrWhiteSpace(topicId))
        {
            var tid = topicId.Trim();
            query = query.Where(l => l.TopicId == tid);
        }

        var superseded = await query.ToListAsync(cancellationToken);
        var preservedActiveCount = await dbContext.Lessons.AsNoTracking()
            .CountAsync(l => l.IsActivePublished && (topicId == null || l.TopicId == topicId), cancellationToken);
        var preservedDraftCount = await dbContext.Lessons.AsNoTracking()
            .CountAsync(l => l.Status == LessonStatuses.Draft && !l.IsActivePublished && !l.PayloadPurged && (topicId == null || l.TopicId == topicId), cancellationToken);

        if (superseded.Count == 0)
        {
            return new SupersededPayloadCleanupResult(0, 0, 0, preservedActiveCount, preservedDraftCount);
        }

        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var ids = superseded.Select(x => x.Id).ToList();
            var titleMap = superseded.ToDictionary(x => x.Id, x => x.Title);

            var attempts = await dbContext.AssessmentAttempts
                .Where(a => a.LessonId != null && ids.Contains(a.LessonId.Value)
                            && (a.HistoricalLessonTitle == null || a.HistoricalLessonTitle == ""))
                .ToListAsync(cancellationToken);
            foreach (var attempt in attempts)
            {
                if (attempt.LessonId.HasValue && titleMap.TryGetValue(attempt.LessonId.Value, out var t))
                {
                    attempt.HistoricalLessonTitle = t;
                }
            }

            long logicalBytesRemoved = 0;
            var now = DateTimeOffset.UtcNow;
            var affectedTopics = new HashSet<string>(StringComparer.Ordinal);

            foreach (var rev in superseded)
            {
                logicalBytesRemoved += Math.Max(0, Encoding.UTF8.GetByteCount(rev.DocumentJson) - 2); // "{}" is 2 bytes
                rev.DocumentJson = "{}";
                rev.PayloadPurged = true;
                rev.PayloadPurgedAtUtc = now;
                rev.UpdatedAtUtc = now;
                affectedTopics.Add(rev.TopicId);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new SupersededPayloadCleanupResult(
                PurgedCount: superseded.Count,
                LogicalBytesRemoved: logicalBytesRemoved,
                AffectedTopicCount: affectedTopics.Count,
                PreservedActiveCount: preservedActiveCount,
                PreservedDraftCount: preservedDraftCount);
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    /// <summary>
    /// Removes correctIndex and explanation from every mandatory level assessment question
    /// before sending a lesson document to Learner-facing endpoints.
    /// </summary>
    public static JsonObject StripMandatoryAssessmentAnswers(string documentJson)
    {
        var node = JsonNode.Parse(documentJson)?.AsObject()
            ?? throw new InvalidOperationException("Stored lesson document JSON is not a valid JSON object.");

        if (node["levels"] is JsonArray levels)
        {
            foreach (var levelNode in levels)
            {
                if (levelNode is not JsonObject levelObj)
                {
                    continue;
                }

                if (levelObj["assessment"] is JsonObject assessment
                    && assessment["questions"] is JsonArray questions)
                {
                    foreach (var qNode in questions)
                    {
                        if (qNode is JsonObject qObj)
                        {
                            qObj.Remove("correctIndex");
                            qObj.Remove("explanation");
                        }
                    }
                }
            }
        }

        return node;
    }

    public static string[] ExtractLevels(string documentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (!doc.RootElement.TryGetProperty("levels", out var levelsEl)
                || levelsEl.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return levelsEl.EnumerateArray()
                .Where(l => l.ValueKind == JsonValueKind.Object && l.TryGetProperty("level", out _))
                .Select(l => l.GetProperty("level").GetString())
                .Where(s => !string.IsNullOrEmpty(s))
                .Cast<string>()
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    public static int ExtractEstimatedMinutes(string documentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (doc.RootElement.TryGetProperty("estimatedMinutes", out var rootMins)
                && rootMins.ValueKind == JsonValueKind.Number
                && rootMins.TryGetInt32(out var rm) && rm > 0)
            {
                return rm;
            }

            if (!doc.RootElement.TryGetProperty("levels", out var levelsEl)
                || levelsEl.ValueKind != JsonValueKind.Array)
            {
                return 0;
            }

            return levelsEl.EnumerateArray()
                .Where(l => l.ValueKind == JsonValueKind.Object
                            && l.TryGetProperty("estimatedMinutes", out var m)
                            && m.TryGetInt32(out _))
                .Select(l => l.GetProperty("estimatedMinutes").GetInt32())
                .FirstOrDefault();
        }
        catch
        {
            return 0;
        }
    }

    internal static void ValidateBlock(
        JsonElement blk,
        string path,
        HashSet<string> seenBlockIds,
        HashSet<string> seenQuestionIds,
        List<string> assetKeys,
        List<string> errors)
    {
        if (blk.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path} must be an object.");
            return;
        }

        var id = RequireNonEmptyString(blk, "id", path, errors);
        if (id is not null && !seenBlockIds.Add(id))
        {
            errors.Add($"Duplicate block id '{id}' within lesson.");
        }

        var type = RequireNonEmptyString(blk, "type", path, errors);
        if (type is null)
        {
            return;
        }

        switch (type)
        {
            case "markdown":
                ValidateExactKeys(blk, ["id", "type", "text"], path, errors);
                RequireNonEmptyString(blk, "text", path, errors);
                break;

            case "code":
                ValidateExactKeys(blk, ["id", "type", "language", "code", "explanation", "runInstructions"], path, errors);
                RequireNonEmptyString(blk, "language", path, errors);
                RequireNonEmptyString(blk, "code", path, errors);
                RequireNonEmptyString(blk, "explanation", path, errors);
                RequireNonEmptyString(blk, "runInstructions", path, errors);
                break;

            case "mermaid":
                ValidateExactKeys(blk, ["id", "type", "diagram", "description"], path, errors);
                RequireNonEmptyString(blk, "diagram", path, errors);
                RequireNonEmptyString(blk, "description", path, errors);
                break;

            case "exercise":
                ValidateExactKeys(blk, ["id", "type", "scenario", "requirements", "hints", "solution"], path, errors);
                RequireNonEmptyString(blk, "scenario", path, errors);
                ValidateStringArray(blk, "requirements", path, minItems: 1, pattern: null, errors);
                ValidateStringArray(blk, "hints", path, minItems: 0, pattern: null, errors);
                RequireNonEmptyString(blk, "solution", path, errors);
                break;

            case "interview":
                ValidateExactKeys(blk, ["id", "type", "question", "answer"], path, errors);
                RequireNonEmptyString(blk, "question", path, errors);
                RequireNonEmptyString(blk, "answer", path, errors);
                break;

            case "flashcard":
                ValidateExactKeys(blk, ["id", "type", "front", "back"], path, errors);
                RequireNonEmptyString(blk, "front", path, errors);
                RequireNonEmptyString(blk, "back", path, errors);
                break;

            case "simulation":
                ValidateExactKeys(blk, ["id", "type", "component", "config"], path, errors);
                var component = RequireNonEmptyString(blk, "component", path, errors);
                if (component is not null && !AllowedSimulations.Contains(component))
                {
                    errors.Add($"{path}.component '{component}' is not a supported simulation component.");
                }
                if (!blk.TryGetProperty("config", out var configEl) || configEl.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{path}.config must be an object.");
                }
                else
                {
                    ValidateExactKeys(configEl, ["initialValue", "updatedValue"], $"{path}.config", errors);
                    RequireInt(configEl, "initialValue", $"{path}.config", min: null, max: null, errors);
                    RequireInt(configEl, "updatedValue", $"{path}.config", min: null, max: null, errors);
                }
                break;

            case "mcq":
                ValidateExactKeys(blk, ["id", "type", "question"], path, errors);
                if (!blk.TryGetProperty("question", out var qEl))
                {
                    errors.Add($"{path}.question is required.");
                }
                else
                {
                    ValidateQuestion(qEl, $"{path}.question", seenQuestionIds, errors);
                }
                break;

            case "pdf":
                ValidateExactKeys(blk, ["id", "type", "assetKey", "title"], path, errors);
                var assetKey = RequireNonEmptyString(blk, "assetKey", path, errors);
                RequireNonEmptyString(blk, "title", path, errors);
                if (assetKey is not null)
                {
                    if (assetKey.Contains("..", StringComparison.Ordinal) || !AssetKeyRegex().IsMatch(assetKey))
                    {
                        errors.Add($"{path}.assetKey '{assetKey}' contains invalid characters or path traversal.");
                    }
                    else
                    {
                        assetKeys.Add(assetKey);
                    }
                }
                break;

            default:
                errors.Add($"{path}.type '{type}' is not a supported content block type.");
                break;
        }
    }

    internal static void ValidateQuestion(
        JsonElement qEl,
        string path,
        HashSet<string> seenQuestionIds,
        List<string> errors)
    {
        if (qEl.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path} must be an object.");
            return;
        }

        ValidateExactKeys(qEl, ["id", "question", "options", "correctIndex", "explanation"], path, errors);

        var qId = RequireNonEmptyString(qEl, "id", path, errors);
        if (qId is not null && !seenQuestionIds.Add(qId))
        {
            errors.Add($"Duplicate question id '{qId}' within lesson.");
        }

        RequireNonEmptyString(qEl, "question", path, errors);
        var options = ValidateStringArray(qEl, "options", path, minItems: 2, pattern: null, errors);
        var correctIdx = RequireInt(qEl, "correctIndex", path, min: 0, max: null, errors);
        if (correctIdx.HasValue && options.Count > 0 && correctIdx.Value >= options.Count)
        {
            errors.Add($"{path}.correctIndex ({correctIdx.Value}) is out of range for {options.Count} option(s).");
        }

        RequireNonEmptyString(qEl, "explanation", path, errors);
    }

    internal static void ValidateExactKeys(
        JsonElement obj,
        IEnumerable<string> allowedKeys,
        string path,
        List<string> errors)
    {
        var allowed = allowedKeys as HashSet<string> ?? new HashSet<string>(allowedKeys, StringComparer.Ordinal);
        foreach (var prop in obj.EnumerateObject())
        {
            if (!allowed.Contains(prop.Name))
            {
                errors.Add($"{path}: unexpected property '{prop.Name}'.");
            }
        }
    }

    internal static string? RequireNonEmptyString(JsonElement obj, string propName, string path, List<string> errors)
    {
        if (!obj.TryGetProperty(propName, out var el))
        {
            errors.Add($"{path}.{propName} is required.");
            return null;
        }

        if (el.ValueKind != JsonValueKind.String)
        {
            errors.Add($"{path}.{propName} must be a string.");
            return null;
        }

        var val = el.GetString();
        if (string.IsNullOrEmpty(val) || val.Trim().Length == 0)
        {
            errors.Add($"{path}.{propName} must be a non-empty string.");
            return null;
        }

        return val;
    }

    internal static int? RequireInt(
        JsonElement obj,
        string propName,
        string path,
        int? min,
        int? max,
        List<string> errors)
    {
        if (!obj.TryGetProperty(propName, out var el))
        {
            errors.Add($"{path}.{propName} is required.");
            return null;
        }

        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var val))
        {
            errors.Add($"{path}.{propName} must be an integer.");
            return null;
        }

        if (min.HasValue && val < min.Value)
        {
            errors.Add($"{path}.{propName} must be >= {min.Value}.");
        }

        if (max.HasValue && val > max.Value)
        {
            errors.Add($"{path}.{propName} must be <= {max.Value}.");
        }

        return val;
    }

    internal static bool TryGetArray(
        JsonElement obj,
        string propName,
        string path,
        int minItems,
        int? maxItems,
        List<string> errors,
        out JsonElement arr)
    {
        if (!obj.TryGetProperty(propName, out arr))
        {
            errors.Add($"{path}.{propName} is required.");
            return false;
        }

        if (arr.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{path}.{propName} must be an array.");
            return false;
        }

        var count = arr.GetArrayLength();
        if (count < minItems)
        {
            errors.Add($"{path}.{propName} must contain at least {minItems} item(s).");
        }

        if (maxItems.HasValue && count > maxItems.Value)
        {
            errors.Add($"{path}.{propName} must contain at most {maxItems.Value} item(s).");
        }

        return true;
    }

    internal static List<string> ValidateStringArray(
        JsonElement obj,
        string propName,
        string path,
        int minItems,
        Regex? pattern,
        List<string> errors)
    {
        var result = new List<string>();
        if (!TryGetArray(obj, propName, path, minItems, maxItems: null, errors, out var arr))
        {
            return result;
        }

        var idx = 0;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{path}.{propName}[{idx++}] must be a string.");
                continue;
            }

            var s = item.GetString();
            if (string.IsNullOrEmpty(s) || s.Trim().Length == 0)
            {
                errors.Add($"{path}.{propName}[{idx++}] must be a non-empty string.");
                continue;
            }

            if (pattern is not null && !pattern.IsMatch(s))
            {
                errors.Add($"{path}.{propName}[{idx}] '{s}' does not match required ID pattern.");
            }

            result.Add(s);
            idx++;
        }

        return result;
    }

    /// <summary>Produces deterministic canonical JSON (sorted object keys) for idempotent hashing.</summary>
    public static string CanonicalizeElement(JsonElement element)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            WriteCanonical(element, writer);
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(JsonElement el, Utf8JsonWriter writer)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in el.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonical(prop.Value, writer);
                }
                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in el.EnumerateArray())
                {
                    WriteCanonical(item, writer);
                }
                writer.WriteEndArray();
                break;

            default:
                el.WriteTo(writer);
                break;
        }
    }

    internal static string ComputeSha256Hex(string input) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    internal static async Task RecordLessonHistoryAsync(
        OverrideDbContext dbContext,
        string sourceName,
        string? contentHash,
        Guid? importedByUserId,
        string status,
        int recordsProcessed,
        int recordsFailed,
        object details,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        dbContext.ImportHistory.Add(new ImportHistory
        {
            Id = Guid.NewGuid(),
            ImportType = ImportTypes.Lesson,
            SourceName = sourceName,
            ContentHash = contentHash,
            ImportedByUserId = importedByUserId,
            Status = status,
            RecordsProcessed = recordsProcessed,
            RecordsFailed = recordsFailed,
            ErrorDetailsJson = JsonSerializer.Serialize(details),
            StartedAtUtc = startedAt,
            CompletedAtUtc = DateTimeOffset.UtcNow
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static LessonValidationResult InvalidResult(List<string> errors, List<string> warnings) =>
        new(false, errors, warnings, null, null);
}

public sealed record LessonValidationSummary(
    string TopicId,
    string Title,
    int Revision,
    string SchemaVersion,
    int LevelCount,
    int SectionCount,
    int BlockCount,
    int QuestionCount,
    int CoveredSubtopicCount,
    string ContentHash,
    bool IdenticalRevisionExists,
    bool DuplicateRevisionConflict);

public sealed record LessonValidationResult(
    bool Valid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    LessonValidationSummary? Summary,
    string? CanonicalJson);

public sealed record LessonImportOutcome(
    string FileName,
    string Status,
    Guid? LessonId,
    string? TopicId,
    string? Title,
    int? Revision,
    string? ContentHash,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    string Message);

public sealed record SupersededPayloadCleanupResult(
    int PurgedCount,
    long LogicalBytesRemoved,
    int AffectedTopicCount,
    int PreservedActiveCount,
    int PreservedDraftCount);
