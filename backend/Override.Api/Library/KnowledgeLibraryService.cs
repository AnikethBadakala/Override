using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;

namespace Override.Api.Library;

public static class KnowledgeLibraryService
{
    public const string CategoryPrefix = "CAT-";
    public const string CollectionPrefix = "COL-";
    public const string TopicPrefix = "TOP-";

    private static readonly SemaphoreSlim ImportLock = new(1, 1);

    private static readonly HashSet<string> AllowedV2RootKeys = new(StringComparer.Ordinal)
    {
        "schemaVersion", "title", "description", "category", "collection",
        "tags", "sources", "levels"
    };

    private static readonly HashSet<string> AllowedV21RootKeys = new(StringComparer.Ordinal)
    {
        "schemaVersion", "topicScope", "title", "description", "category", "collection",
        "tags", "sources", "levels"
    };

    private static readonly string[] RequiredV2Levels = ["beginner", "intermediate", "advanced"];

    /// <summary>
    /// Normalizes a title for duplicate detection (lowercase, collapsed whitespace, trimmed punctuation spacing).
    /// </summary>
    public static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var chars = title.Trim().ToLowerInvariant().ToCharArray();
        var sb = new System.Text.StringBuilder(chars.Length);
        var lastWasSpace = true;
        foreach (var ch in chars)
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

    public static string GenerateCategoryId() => GeneratePrefixedId(CategoryPrefix);
    public static string GenerateCollectionId() => GeneratePrefixedId(CollectionPrefix);
    public static string GenerateTopicId() => GeneratePrefixedId(TopicPrefix);

    private static string GeneratePrefixedId(string prefix)
    {
        var hex = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
        return $"{prefix}{hex}";
    }

    public static string[] ParseTags(string? tagsJson)
    {
        if (string.IsNullOrWhiteSpace(tagsJson))
        {
            return [];
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<string[]>(tagsJson);
            return parsed is null
                ? []
                : parsed
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
        }
        catch
        {
            return [];
        }
    }

    public static string SerializeTags(IEnumerable<string>? tags)
    {
        if (tags is null)
        {
            return "[]";
        }

        var normalized = tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return JsonSerializer.Serialize(normalized);
    }

    public static string ResolveCategoryId(CatalogNode node, IReadOnlyDictionary<string, CatalogNode> nodeMap)
    {
        if (!string.IsNullOrEmpty(node.CategoryId))
        {
            return node.CategoryId;
        }

        if (string.Equals(node.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal))
        {
            return node.Id;
        }

        if (!string.IsNullOrEmpty(node.ParentId) && nodeMap.TryGetValue(node.ParentId, out var parent))
        {
            if (string.Equals(parent.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal))
            {
                return parent.Id;
            }
            if (!string.IsNullOrEmpty(parent.ParentId))
            {
                return parent.ParentId;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Validates a Content Schema V2.0 independent topic JSON payload.
    /// Does not require topicId, revision, coveredSubtopicIds, prerequisiteIds, catalogNodeId, or parentCatalogId.
    /// </summary>
    public static async Task<V2LessonValidationResult> ValidateV2Async(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string? targetTopicId,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var duplicateMatches = new List<DuplicateTopicWarning>();

        if (jsonBytes.Length == 0)
        {
            errors.Add("Topic JSON file is empty.");
            return new V2LessonValidationResult(false, errors, warnings, duplicateMatches, null, null);
        }

        if (jsonBytes.Length > LessonService.MaxLessonBytes)
        {
            errors.Add($"Topic JSON exceeds maximum allowed size of {LessonService.MaxLessonBytes / (1024 * 1024)} MB.");
            return new V2LessonValidationResult(false, errors, warnings, duplicateMatches, null, null);
        }

        // Check if this is a Universal Tagged Markdown parsed payload (schemaVersion "3.0")
        try
        {
            using var peekDoc = JsonDocument.Parse(jsonBytes, LessonService.SafeJsonOptions);
            if (peekDoc.RootElement.ValueKind == JsonValueKind.Object
                && peekDoc.RootElement.TryGetProperty("schemaVersion", out var svEl)
                && svEl.ValueKind == JsonValueKind.String
                && KnowledgeMarkdownParser.IsUniversalSchemaVersion(svEl.GetString()))
            {
                return await ValidateUniversalCanonicalAsync(dbContext, peekDoc.RootElement, targetTopicId, cancellationToken);
            }
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid JSON syntax: {ex.Message}");
            return new V2LessonValidationResult(false, errors, warnings, duplicateMatches, null, null);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(jsonBytes, LessonService.SafeJsonOptions);
        }
        catch (JsonException ex)
        {
            errors.Add($"Invalid JSON syntax: {ex.Message}");
            return new V2LessonValidationResult(false, errors, warnings, duplicateMatches, null, null);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add("Topic package root must be a JSON object.");
                return new V2LessonValidationResult(false, errors, warnings, duplicateMatches, null, null);
            }

            var schemaVersion = LessonService.RequireNonEmptyString(root, "schemaVersion", "root", errors);
            var isV21 = string.Equals(schemaVersion, LessonHierarchy.SchemaVersionV21, StringComparison.Ordinal);
            if (schemaVersion is not null && !LessonHierarchy.IsSupportedV2Schema(schemaVersion))
            {
                errors.Add($"Unsupported schemaVersion '{schemaVersion}'. Expected '{LessonHierarchy.SchemaVersionV2}' or '{LessonHierarchy.SchemaVersionV21}'.");
            }

            LessonService.ValidateExactKeys(root, isV21 ? AllowedV21RootKeys : AllowedV2RootKeys, "root", errors);

            string? topicScope = null;
            if (isV21 && root.TryGetProperty("topicScope", out var scopeEl) && scopeEl.ValueKind != JsonValueKind.Null)
            {
                if (scopeEl.ValueKind != JsonValueKind.String || LessonHierarchy.NormalizeTopicScope(scopeEl.GetString()) is null)
                {
                    errors.Add("root.topicScope must be 'focused', 'comprehensive', or 'hybrid' when provided.");
                }
                else
                {
                    topicScope = LessonHierarchy.NormalizeTopicScope(scopeEl.GetString());
                }
            }

            var title = LessonService.RequireNonEmptyString(root, "title", "root", errors);
            var description = LessonService.RequireNonEmptyString(root, "description", "root", errors);

            string? suggestedCategory = null;
            if (root.TryGetProperty("category", out var catEl) && catEl.ValueKind != JsonValueKind.Null)
            {
                if (catEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(catEl.GetString()))
                {
                    errors.Add("root.category must be a non-empty string when provided.");
                }
                else
                {
                    suggestedCategory = catEl.GetString()!.Trim();
                }
            }

            string? suggestedCollection = null;
            if (root.TryGetProperty("collection", out var colEl) && colEl.ValueKind != JsonValueKind.Null)
            {
                if (colEl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(colEl.GetString()))
                {
                    errors.Add("root.collection must be a non-empty string when provided.");
                }
                else
                {
                    suggestedCollection = colEl.GetString()!.Trim();
                }
            }

            var tags = LessonService.ValidateStringArray(root, "tags", "root", minItems: 0, pattern: null, errors);

            if (LessonService.TryGetArray(root, "sources", "root", minItems: 1, maxItems: null, errors, out var sourcesEl))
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
                    LessonService.ValidateExactKeys(src, ["name", "locator"], path, errors);
                    LessonService.RequireNonEmptyString(src, "name", path, errors);
                    LessonService.RequireNonEmptyString(src, "locator", path, errors);
                }
            }

            var seenLevels = new HashSet<string>(StringComparer.Ordinal);
            var seenNodeIds = new HashSet<string>(StringComparer.Ordinal);
            var seenSectionIds = new HashSet<string>(StringComparer.Ordinal);
            var seenBlockIds = new HashSet<string>(StringComparer.Ordinal);
            var seenQuestionIds = new HashSet<string>(StringComparer.Ordinal);
            var assetKeys = new List<string>();
            var levelSummaries = new List<V2LevelSummary>();
            var chapterCount = 0;
            var subtopicCount = 0;
            var sectionCount = 0;
            var blockCount = 0;
            var questionCount = 0;
            var totalEstimatedMinutes = 0;

            if (LessonService.TryGetArray(root, "levels", "root", minItems: 3, maxItems: 3, errors, out var levelsEl))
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

                    LessonService.ValidateExactKeys(
                        levelEl,
                        isV21
                            ? ["level", "objectives", "estimatedMinutes", "sections", "chapters", "assessment"]
                            : ["level", "objectives", "estimatedMinutes", "sections", "assessment"],
                        levelPath,
                        errors);

                    var levelName = LessonService.RequireNonEmptyString(levelEl, "level", levelPath, errors);
                    if (levelName is not null)
                    {
                        if (!LessonService.AllowedLevels.Contains(levelName))
                        {
                            errors.Add($"{levelPath}.level '{levelName}' must be beginner, intermediate, or advanced.");
                        }
                        else if (!seenLevels.Add(levelName))
                        {
                            errors.Add($"Duplicate difficulty level '{levelName}' within topic package.");
                        }
                    }

                    LessonService.ValidateStringArray(levelEl, "objectives", levelPath, minItems: 1, pattern: null, errors);
                    var estMin = LessonService.RequireInt(levelEl, "estimatedMinutes", levelPath, min: 1, max: null, errors) ?? 0;
                    totalEstimatedMinutes += estMin;

                    var lvlSectionsBefore = sectionCount;
                    var lvlChaptersBefore = chapterCount;
                    var lvlSubtopicsBefore = subtopicCount;
                    var lvlNodeCount = 0;
                    var lvlSectionCount = 0;

                    if (!isV21)
                    {
                        // Strict V2.0 backward-compatible flat sections validation
                        if (LessonService.TryGetArray(levelEl, "sections", levelPath, minItems: 1, maxItems: null, errors, out var sectionsEl))
                        {
                            LessonHierarchy.ValidateSectionList(
                                sectionsEl, levelPath, LessonService.AllowedSectionKinds,
                                seenNodeIds, seenSectionIds, seenBlockIds, seenQuestionIds, assetKeys,
                                ref lvlSectionCount, ref sectionCount, ref blockCount, errors);
                        }
                    }
                    else
                    {
                        var hasDirectSections = false;
                        var hasChapters = false;

                        if (levelEl.TryGetProperty("sections", out var directSecsEl) && directSecsEl.ValueKind != JsonValueKind.Null)
                        {
                            if (directSecsEl.ValueKind != JsonValueKind.Array)
                            {
                                errors.Add($"{levelPath}.sections must be an array.");
                            }
                            else if (directSecsEl.GetArrayLength() > 0)
                            {
                                hasDirectSections = true;
                                LessonHierarchy.ValidateSectionList(
                                    directSecsEl, levelPath, LessonHierarchy.AllowedV21SectionKinds,
                                    seenNodeIds, seenSectionIds, seenBlockIds, seenQuestionIds, assetKeys,
                                    ref lvlSectionCount, ref sectionCount, ref blockCount, errors);
                            }
                        }

                        if (levelEl.TryGetProperty("chapters", out var chaptersEl) && chaptersEl.ValueKind != JsonValueKind.Null)
                        {
                            if (chaptersEl.ValueKind != JsonValueKind.Array)
                            {
                                errors.Add($"{levelPath}.chapters must be an array.");
                            }
                            else if (chaptersEl.GetArrayLength() > 0)
                            {
                                hasChapters = true;
                                LessonHierarchy.ValidateChapters(
                                    chaptersEl, levelPath, LessonHierarchy.AllowedV21SectionKinds,
                                    seenNodeIds, seenSectionIds, seenBlockIds, seenQuestionIds, assetKeys,
                                    ref lvlNodeCount, ref lvlSectionCount,
                                    ref chapterCount, ref subtopicCount, ref sectionCount, ref blockCount,
                                    errors);
                            }
                        }

                        if (!hasDirectSections && !hasChapters)
                        {
                            errors.Add($"{levelPath} must contain at least one direct section or chapter.");
                        }
                    }

                    var lvlSections = sectionCount - lvlSectionsBefore;
                    var lvlChapters = chapterCount - lvlChaptersBefore;
                    var lvlSubtopics = subtopicCount - lvlSubtopicsBefore;

                    var lvlQuestions = 0;
                    if (!levelEl.TryGetProperty("assessment", out var assessmentEl)
                        || assessmentEl.ValueKind != JsonValueKind.Object)
                    {
                        errors.Add($"{levelPath}.assessment must be an object.");
                    }
                    else
                    {
                        var assessPath = $"{levelPath}.assessment";
                        LessonService.ValidateExactKeys(assessmentEl, ["passPercent", "questions"], assessPath, errors);
                        LessonService.RequireInt(assessmentEl, "passPercent", assessPath, min: 1, max: 100, errors);

                        if (LessonService.TryGetArray(assessmentEl, "questions", assessPath, minItems: 3, maxItems: null, errors, out var questionsEl))
                        {
                            var qIdx = 0;
                            foreach (var qEl in questionsEl.EnumerateArray())
                            {
                                lvlQuestions++;
                                questionCount++;
                                LessonService.ValidateQuestion(qEl, $"{assessPath}.questions[{qIdx++}]", seenQuestionIds, errors);
                            }
                        }
                    }

                    if (levelName is not null)
                    {
                        levelSummaries.Add(new V2LevelSummary(levelName, lvlSections, estMin, lvlQuestions, lvlChapters, lvlSubtopics));
                    }
                }

                // Require all 3 distinct levels for V2.0
                foreach (var req in RequiredV2Levels)
                {
                    if (!seenLevels.Contains(req))
                    {
                        errors.Add($"Content Schema V2.0 requires all three distinct difficulty levels. Missing '{req}'.");
                    }
                }
            }

            // PDF asset warnings (non-blocking; storage upload deferred)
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
                        warnings.Add($"PDF asset key '{key}' is not yet uploaded to storage. A placeholder will be displayed until asset storage is integrated.");
                    }
                }
            }

            var canonicalJson = LessonService.CanonicalizeElement(root);
            var contentHash = LessonService.ComputeSha256Hex(canonicalJson);

            // Check for potential duplicate titles (exact and normalized match; warning only)
            if (title is not null)
            {
                var normalizedTitle = NormalizeTitle(title);
                var activeTopics = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .Where(n => n.NodeType == CatalogNodeTypes.Topic
                                && n.IsActiveLibrary
                                && !n.IsArchived
                                && !n.IsContentDeleted
                                && (targetTopicId == null || n.Id != targetTopicId))
                    .Select(n => new { n.Id, n.Name, n.LearningTrack, n.ModuleName })
                    .ToListAsync(cancellationToken);

                var potentialDupes = activeTopics
                    .Where(n => string.Equals(NormalizeTitle(n.Name), normalizedTitle, StringComparison.Ordinal))
                    .Take(5)
                    .ToList();

                foreach (var d in potentialDupes)
                {
                    duplicateMatches.Add(new DuplicateTopicWarning(d.Id, d.Name, d.LearningTrack, d.ModuleName));
                    warnings.Add(
                        $"An active topic titled '{d.Name}' already exists"
                        + (d.LearningTrack is not null ? $" in {d.LearningTrack}" : string.Empty)
                        + (d.ModuleName is not null ? $" / {d.ModuleName}" : string.Empty)
                        + ". To update it, switch to Update Existing Topic mode.");
                }
            }

            int? currentRevision = null;
            int? nextRevision = 1;
            var identicalRevisionExists = false;

            if (!string.IsNullOrWhiteSpace(targetTopicId))
            {
                var existingTargetRevs = await dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => l.TopicId == targetTopicId)
                    .Select(l => new { l.Revision, l.ContentHash })
                    .ToListAsync(cancellationToken);

                if (existingTargetRevs.Count > 0)
                {
                    currentRevision = existingTargetRevs.Max(r => r.Revision);
                    nextRevision = currentRevision + 1;
                    identicalRevisionExists = existingTargetRevs.Any(r =>
                        string.Equals(r.ContentHash, contentHash, StringComparison.Ordinal));
                    if (identicalRevisionExists)
                    {
                        warnings.Add($"An identical revision already exists for topic '{targetTopicId}'. Import will be a no-op.");
                    }
                }
            }

            var summary = title is not null && description is not null
                ? new V2LessonValidationSummary(
                    Title: title.Trim(),
                    Description: description.Trim(),
                    SuggestedCategory: suggestedCategory,
                    SuggestedCollection: suggestedCollection,
                    Tags: tags.ToArray(),
                    SchemaVersion: schemaVersion ?? string.Empty,
                    LevelCount: seenLevels.Count,
                    SectionCount: sectionCount,
                    BlockCount: blockCount,
                    QuestionCount: questionCount,
                    TotalEstimatedMinutes: totalEstimatedMinutes,
                    Levels: levelSummaries,
                    ContentHash: contentHash,
                    CurrentRevision: currentRevision,
                    NextRevision: nextRevision ?? 1,
                    IdenticalRevisionExists: identicalRevisionExists,
                    TopicScope: topicScope,
                    ChapterCount: chapterCount,
                    SubtopicCount: subtopicCount)
                : null;

            return new V2LessonValidationResult(
                Valid: errors.Count == 0,
                Errors: errors,
                Warnings: warnings,
                DuplicateWarnings: duplicateMatches,
                Summary: summary,
                CanonicalJson: errors.Count == 0 ? canonicalJson : null);
        }
    }

    /// <summary>
    /// Validates a Universal Tagged Markdown document directly (returns line-numbered errors).
    /// </summary>
    public static async Task<V2LessonValidationResult> ValidateUniversalMarkdownAsync(
        OverrideDbContext dbContext,
        byte[] markdownBytes,
        string? targetTopicId,
        CancellationToken cancellationToken)
    {
        var parsed = KnowledgeMarkdownParser.Parse(markdownBytes);
        if (!parsed.IsValid || parsed.CanonicalJson is null)
        {
            return new V2LessonValidationResult(
                Valid: false,
                Errors: parsed.Errors.Select(e => e.ToString()).ToArray(),
                Warnings: parsed.Warnings,
                DuplicateWarnings: [],
                Summary: null,
                CanonicalJson: null);
        }

        using var doc = JsonDocument.Parse(parsed.CanonicalJson);
        return await ValidateUniversalCanonicalAsync(dbContext, doc.RootElement, targetTopicId, cancellationToken);
    }

    private static async Task<V2LessonValidationResult> ValidateUniversalCanonicalAsync(
        OverrideDbContext dbContext,
        JsonElement root,
        string? targetTopicId,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var duplicateMatches = new List<DuplicateTopicWarning>();

        var title = root.TryGetProperty("title", out var tEl) ? tEl.GetString()?.Trim() : null;
        var description = root.TryGetProperty("description", out var dEl) ? dEl.GetString()?.Trim() : null;
        var suggestedCategory = root.TryGetProperty("category", out var cEl) && cEl.ValueKind == JsonValueKind.String ? cEl.GetString()?.Trim() : null;
        var suggestedCollection = root.TryGetProperty("collection", out var colEl) && colEl.ValueKind == JsonValueKind.String ? colEl.GetString()?.Trim() : null;
        var topicScope = root.TryGetProperty("topicScope", out var scEl) && scEl.ValueKind == JsonValueKind.String ? scEl.GetString()?.Trim() : "focused";
        var estimatedMinutes = root.TryGetProperty("estimatedMinutes", out var emEl)
                               && emEl.ValueKind == JsonValueKind.Number
                               && emEl.TryGetInt32(out var em)
            ? em
            : 0;

        var tags = new List<string>();
        if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in tagsEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                {
                    tags.Add(item.GetString()!.Trim());
                }
            }
        }

        var flattened = LessonHierarchy.FlattenLevelSections(root);
        var chapterCount = root.TryGetProperty("chapters", out var chEl) && chEl.ValueKind == JsonValueKind.Array ? chEl.GetArrayLength() : 0;
        var conceptCount = 0;
        if (root.TryGetProperty("chapters", out var chCountEl) && chCountEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var ch in chCountEl.EnumerateArray())
            {
                if (ch.TryGetProperty("subtopics", out var subEl) && subEl.ValueKind == JsonValueKind.Array)
                {
                    conceptCount += subEl.GetArrayLength();
                }
            }
        }

        var blockCount = 0;
        var questionCount = 0;
        foreach (var sec in flattened)
        {
            if (sec.Element.TryGetProperty("blocks", out var blks) && blks.ValueKind == JsonValueKind.Array)
            {
                blockCount += blks.GetArrayLength();
                foreach (var b in blks.EnumerateArray())
                {
                    if (b.TryGetProperty("type", out var bt) && bt.GetString() == "inlineQuiz")
                    {
                        questionCount++;
                    }
                }
            }
        }

        var canonicalJson = LessonService.CanonicalizeElement(root);
        var contentHash = LessonService.ComputeSha256Hex(canonicalJson);

        if (title is not null)
        {
            var normalizedTitle = NormalizeTitle(title);
            var activeTopics = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic
                            && n.IsActiveLibrary
                            && !n.IsArchived
                            && !n.IsContentDeleted
                            && (targetTopicId == null || n.Id != targetTopicId))
                .Select(n => new { n.Id, n.Name, n.LearningTrack, n.ModuleName })
                .ToListAsync(cancellationToken);

            foreach (var d in activeTopics.Where(n => string.Equals(NormalizeTitle(n.Name), normalizedTitle, StringComparison.Ordinal)).Take(5))
            {
                duplicateMatches.Add(new DuplicateTopicWarning(d.Id, d.Name, d.LearningTrack, d.ModuleName));
                warnings.Add(
                    $"An active topic titled '{d.Name}' already exists"
                    + (d.LearningTrack is not null ? $" in {d.LearningTrack}" : string.Empty)
                    + ". To update it, switch to Update Existing Topic mode.");
            }
        }

        int? currentRevision = null;
        var nextRevision = 1;
        var identicalRevisionExists = false;

        if (!string.IsNullOrWhiteSpace(targetTopicId))
        {
            var existingTargetRevs = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == targetTopicId)
                .Select(l => new { l.Revision, l.ContentHash })
                .ToListAsync(cancellationToken);

            if (existingTargetRevs.Count > 0)
            {
                currentRevision = existingTargetRevs.Max(r => r.Revision);
                nextRevision = currentRevision.Value + 1;
                identicalRevisionExists = existingTargetRevs.Any(r =>
                    string.Equals(r.ContentHash, contentHash, StringComparison.Ordinal));
                if (identicalRevisionExists)
                {
                    warnings.Add($"An identical revision already exists for topic '{targetTopicId}'. Import will be a no-op.");
                }
            }
        }

        var summary = title is not null && description is not null
            ? new V2LessonValidationSummary(
                Title: title,
                Description: description,
                SuggestedCategory: suggestedCategory,
                SuggestedCollection: suggestedCollection,
                Tags: tags.ToArray(),
                SchemaVersion: KnowledgeMarkdownParser.CanonicalSchemaVersion,
                LevelCount: 0,
                SectionCount: flattened.Count,
                BlockCount: blockCount,
                QuestionCount: questionCount,
                TotalEstimatedMinutes: estimatedMinutes,
                Levels: [],
                ContentHash: contentHash,
                CurrentRevision: currentRevision,
                NextRevision: nextRevision,
                IdenticalRevisionExists: identicalRevisionExists,
                TopicScope: topicScope,
                ChapterCount: chapterCount,
                SubtopicCount: conceptCount)
            : null;

        return new V2LessonValidationResult(
            Valid: errors.Count == 0,
            Errors: errors,
            Warnings: warnings,
            DuplicateWarnings: duplicateMatches,
            Summary: summary,
            CanonicalJson: errors.Count == 0 ? canonicalJson : null);
    }

    /// <summary>
    /// Mode A — Imports a V2.0 JSON package as a brand-new independent topic (Draft revision 1).
    /// </summary>
    public static async Task<LessonImportOutcome> ImportNewTopicV2Async(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string sourceName,
        string categoryId,
        string? collectionId,
        bool confirmDuplicate,
        Guid? importedByUserId,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var safeSourceName = NormalizeSourceName(sourceName);

        var validation = await ValidateV2Async(dbContext, jsonBytes, targetTopicId: null, cancellationToken);
        if (!validation.Valid || validation.Summary is null || validation.CanonicalJson is null)
        {
            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, validation.Summary?.ContentHash, importedByUserId,
                ImportStatuses.Failed, 0, Math.Max(1, validation.Errors.Count),
                new { mode = "create-v2", errors = validation.Errors, warnings = validation.Warnings },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Failed, null, null,
                validation.Summary?.Title, null, validation.Summary?.ContentHash,
                validation.Errors, validation.Warnings, "V2.0 validation failed. Topic was not created.");
        }

        var summary = validation.Summary;

        await ImportLock.WaitAsync(cancellationToken);
        try
        {
            // Retry/concurrency idempotency: prevent creating a duplicate topic with the exact same V2.0/V2.1 content hash unless explicitly confirmed.
            if (!confirmDuplicate)
            {
                var identicalLesson = await dbContext.Lessons
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.ContentHash == summary.ContentHash && (l.SchemaVersion == "2.0" || l.SchemaVersion == "2.1" || l.SchemaVersion == "3.0"), cancellationToken);

                if (identicalLesson is not null)
                {
                    await LessonService.RecordLessonHistoryAsync(
                        dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                        ImportStatuses.NoOp, 1, 0,
                        new { mode = "create-v2", note = "Identical V2.0/V2.1 content already imported.", topicId = identicalLesson.TopicId, lessonId = identicalLesson.Id },
                        startedAt, cancellationToken);

                    return new LessonImportOutcome(
                        safeSourceName, ImportStatuses.NoOp, identicalLesson.Id, identicalLesson.TopicId,
                        identicalLesson.Title, identicalLesson.Revision, identicalLesson.ContentHash,
                        [], validation.Warnings,
                        $"Identical content already exists on topic '{identicalLesson.Title}' (Rev {identicalLesson.Revision}). No duplicate created.");
                }
            }

            // Warn/require confirmation if a topic with the same normalized title exists.
            if (validation.DuplicateWarnings.Count > 0 && !confirmDuplicate)
            {
                var dupNames = string.Join(", ", validation.DuplicateWarnings.Select(d => $"'{d.Title}' ({d.TopicId})"));
                await LessonService.RecordLessonHistoryAsync(
                    dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                    ImportStatuses.Conflict, 0, 1,
                    new { mode = "create-v2", note = "Duplicate title requires explicit confirmation.", matches = validation.DuplicateWarnings },
                    startedAt, cancellationToken);

                return new LessonImportOutcome(
                    safeSourceName, ImportStatuses.Conflict, null, null, summary.Title, null, summary.ContentHash,
                    [$"A topic with a matching title already exists: {dupNames}. Use 'Update Existing Topic' to add a revision, or confirm intentional duplicate creation."],
                    validation.Warnings,
                    "Duplicate topic title detected. Confirm to create a separate topic or switch to Update Existing Topic.");
            }

        // Validate category and optional collection
        var category = await dbContext.CatalogNodes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == categoryId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);

        if (category is null)
        {
            var err = $"Selected category '{categoryId}' was not found.";
            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Failed, null, null, summary.Title, null, summary.ContentHash,
                [err], validation.Warnings, err);
        }

        CatalogNode? collection = null;
        if (!string.IsNullOrWhiteSpace(collectionId))
        {
            collection = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == collectionId && n.NodeType == CatalogNodeTypes.Module, cancellationToken);

            if (collection is null)
            {
                var err = $"Selected collection '{collectionId}' was not found.";
                return new LessonImportOutcome(
                    safeSourceName, ImportStatuses.Failed, null, null, summary.Title, null, summary.ContentHash,
                    [err], validation.Warnings, err);
            }

            if (!string.Equals(collection.ParentId, category.Id, StringComparison.Ordinal))
            {
                var err = $"Collection '{collection.Name}' does not belong to category '{category.Name}'.";
                return new LessonImportOutcome(
                    safeSourceName, ImportStatuses.Failed, null, null, summary.Title, null, summary.ContentHash,
                    [err], validation.Warnings, err);
            }
        }

        var parentId = collection?.Id ?? category.Id;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var maxOrder = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId == parentId)
                .Select(n => (int?)n.DisplayOrder)
                .MaxAsync(cancellationToken) ?? 0;

            var now = DateTimeOffset.UtcNow;
            var topicId = GenerateTopicId();

            var topicNode = new CatalogNode
            {
                Id = topicId,
                ParentId = parentId,
                CategoryId = category.Id,
                NodeType = CatalogNodeTypes.Topic,
                Name = summary.Title,
                Description = summary.Description,
                LearningTrack = category.Name,
                ModuleName = collection?.Name,
                Sequence = $"IND-{maxOrder + 1:D3}",
                DisplayOrder = maxOrder + 1,
                TagsJson = SerializeTags(summary.Tags),
                TopicScope = summary.TopicScope,
                IsLearnable = true,
                IsActiveLibrary = true,
                IsArchived = false,
                IsLegacy = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            var lesson = new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = topicId,
                Revision = 1,
                Title = summary.Title,
                SchemaVersion = summary.SchemaVersion,
                Status = LessonStatuses.Draft,
                IsActivePublished = false,
                DocumentJson = validation.CanonicalJson,
                ContentHash = summary.ContentHash,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.CatalogNodes.Add(topicNode);
            dbContext.Lessons.Add(lesson);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                ImportStatuses.Succeeded, 1, 0,
                new { mode = "create-v2", topicId, lessonId = lesson.Id, revision = 1, categoryId = category.Id, collectionId = collection?.Id, confirmDuplicate },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Succeeded, lesson.Id, topicId, summary.Title, 1, summary.ContentHash,
                [], validation.Warnings, $"Created independent topic '{summary.Title}' (Rev 1) as Draft.");
        }
        catch (Exception ex)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            dbContext.ChangeTracker.Clear();
            var safeErr = $"Database error while creating independent topic ({ex.GetType().Name}). Transaction rolled back.";
            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                ImportStatuses.Failed, 0, 1,
                new { mode = "create-v2", errors = new[] { safeErr } },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Failed, null, null, summary.Title, null, summary.ContentHash,
                [safeErr], validation.Warnings, safeErr);
        }
        }
        finally
        {
            ImportLock.Release();
        }
    }

    /// <summary>
    /// Mode B — Imports a V2.0 JSON package as the next Draft revision of an explicitly selected existing topic.
    /// </summary>
    public static async Task<LessonImportOutcome> ImportTopicRevisionV2Async(
        OverrideDbContext dbContext,
        byte[] jsonBytes,
        string sourceName,
        string targetTopicId,
        Guid? importedByUserId,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var safeSourceName = NormalizeSourceName(sourceName);

        await ImportLock.WaitAsync(cancellationToken);
        try
        {
            var targetTopic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == targetTopicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);

            if (targetTopic is null)
            {
                var err = $"Target topic '{targetTopicId}' was not found. Revision import never creates a new topic.";
                return new LessonImportOutcome(
                    safeSourceName, ImportStatuses.Failed, null, targetTopicId, null, null, null,
                    [err], [], err);
            }

        var validation = await ValidateV2Async(dbContext, jsonBytes, targetTopicId, cancellationToken);
        if (!validation.Valid || validation.Summary is null || validation.CanonicalJson is null)
        {
            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, validation.Summary?.ContentHash, importedByUserId,
                ImportStatuses.Failed, 0, Math.Max(1, validation.Errors.Count),
                new { mode = "update-v2", targetTopicId, errors = validation.Errors },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Failed, null, targetTopicId,
                validation.Summary?.Title, null, validation.Summary?.ContentHash,
                validation.Errors, validation.Warnings, "V2.0 validation failed. Revision was not created.");
        }

        var summary = validation.Summary;
        var isRelational = dbContext.Database.IsRelational();
        await using var transaction = isRelational
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var existingRevs = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == targetTopicId)
                .Select(l => new { l.Id, l.Revision, l.ContentHash })
                .ToListAsync(cancellationToken);

            var identical = existingRevs.FirstOrDefault(r =>
                string.Equals(r.ContentHash, summary.ContentHash, StringComparison.Ordinal));

            if (identical is not null)
            {
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                await LessonService.RecordLessonHistoryAsync(
                    dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                    ImportStatuses.NoOp, 1, 0,
                    new { mode = "update-v2", targetTopicId, revision = identical.Revision, note = "Identical revision already exists." },
                    startedAt, cancellationToken);

                return new LessonImportOutcome(
                    safeSourceName, ImportStatuses.NoOp, identical.Id, targetTopicId,
                    targetTopic.Name, identical.Revision, identical.ContentHash,
                    [], validation.Warnings,
                    $"Revision {identical.Revision} already exists for '{targetTopic.Name}' with identical content (no-op).");
            }

            var nextRev = existingRevs.Count > 0 ? existingRevs.Max(r => r.Revision) + 1 : 1;
            var now = DateTimeOffset.UtcNow;

            var lesson = new Lesson
            {
                Id = Guid.NewGuid(),
                TopicId = targetTopicId,
                Revision = nextRev,
                Title = summary.Title,
                SchemaVersion = summary.SchemaVersion,
                Status = LessonStatuses.Draft,
                IsActivePublished = false,
                DocumentJson = validation.CanonicalJson,
                ContentHash = summary.ContentHash,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            // Mark target topic active without changing its ID or legacy provenance.
            // If content was previously deleted, re-uploading restores availability while preserving historical learner records.
            targetTopic.IsActiveLibrary = true;
            if (!string.IsNullOrWhiteSpace(summary.TopicScope))
            {
                targetTopic.TopicScope = summary.TopicScope;
            }
            if (targetTopic.IsContentDeleted)
            {
                targetTopic.IsContentDeleted = false;
                targetTopic.ContentDeletedAtUtc = null;
            }
            targetTopic.UpdatedAtUtc = now;

            dbContext.Lessons.Add(lesson);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                ImportStatuses.Succeeded, 1, 0,
                new { mode = "update-v2", targetTopicId, lessonId = lesson.Id, revision = nextRev },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Succeeded, lesson.Id, targetTopicId,
                summary.Title, nextRev, summary.ContentHash,
                [], validation.Warnings,
                $"Saved '{summary.Title}' as Draft Revision {nextRev} for topic '{targetTopic.Name}'.");
        }
        catch (Exception ex)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            dbContext.ChangeTracker.Clear();
            var safeErr = $"Database error while creating topic revision ({ex.GetType().Name}). Transaction rolled back.";
            await LessonService.RecordLessonHistoryAsync(
                dbContext, safeSourceName, summary.ContentHash, importedByUserId,
                ImportStatuses.Failed, 0, 1,
                new { mode = "update-v2", targetTopicId, errors = new[] { safeErr } },
                startedAt, cancellationToken);

            return new LessonImportOutcome(
                safeSourceName, ImportStatuses.Failed, null, targetTopicId,
                summary.Title, null, summary.ContentHash,
                [safeErr], validation.Warnings, safeErr);
        }
        }
        finally
        {
            ImportLock.Release();
        }
    }

    private static string NormalizeSourceName(string? sourceName)
    {
        var safe = string.IsNullOrWhiteSpace(sourceName) ? "topic.json" : sourceName.Trim();
        return safe.Length > 300 ? safe[..300] : safe;
    }
}

public sealed record DuplicateTopicWarning(
    string TopicId,
    string Title,
    string? CategoryName,
    string? CollectionName);

public sealed record V2LevelSummary(
    string Level,
    int SectionCount,
    int EstimatedMinutes,
    int QuestionCount,
    int ChapterCount = 0,
    int SubtopicCount = 0);

public sealed record V2LessonValidationSummary(
    string Title,
    string Description,
    string? SuggestedCategory,
    string? SuggestedCollection,
    IReadOnlyList<string> Tags,
    string SchemaVersion,
    int LevelCount,
    int SectionCount,
    int BlockCount,
    int QuestionCount,
    int TotalEstimatedMinutes,
    IReadOnlyList<V2LevelSummary> Levels,
    string ContentHash,
    int? CurrentRevision,
    int NextRevision,
    bool IdenticalRevisionExists,
    string? TopicScope = null,
    int ChapterCount = 0,
    int SubtopicCount = 0);

public sealed record V2LessonValidationResult(
    bool Valid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<DuplicateTopicWarning> DuplicateWarnings,
    V2LessonValidationSummary? Summary,
    string? CanonicalJson);
