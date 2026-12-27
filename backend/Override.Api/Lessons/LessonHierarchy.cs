using System.Text.Json;
using System.Text.RegularExpressions;
using Override.Api.Data;

namespace Override.Api.Lessons;

public static partial class LessonHierarchy
{
    public const string SchemaVersionV2 = "2.0";
    public const string SchemaVersionV21 = "2.1";

    public const int MaxNestingDepth = 4; // Chapter (1) -> Subtopic (2) -> Nested Subtopic (3) -> Deeper Subtopic (4)
    public const int MaxChaptersPerLevel = 50;
    public const int MaxSubtopicsPerNode = 50;
    public const int MaxTotalNodesPerLevel = 400;
    public const int MaxSectionsPerLevel = 500;

    public const string HierarchySeparator = " → ";

    public static readonly HashSet<string> AllowedTopicScopes = new(StringComparer.Ordinal)
    {
        TopicScopes.Focused,
        TopicScopes.Comprehensive,
        TopicScopes.Hybrid
    };

    /// <summary>
    /// Extended section kinds supported in Content Schema V2.1 (strictly superset of V2.0 kinds).
    /// </summary>
    public static readonly HashSet<string> AllowedV21SectionKinds = new(StringComparer.Ordinal)
    {
        // V2.0 core kinds
        "what", "why", "how", "examples", "deep-dive",
        "common-mistakes", "practice", "interview", "summary",
        // V2.1 subtopic-level kinds
        "description", "purpose", "prerequisites", "internal-working",
        "usage", "problem", "comparison", "benefits", "drawbacks",
        "limitations", "alternatives", "implementation", "diagrams",
        "scenarios", "performance", "security", "troubleshooting",
        "quiz", "flashcards", "exercises"
    };

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:-]{0,119}$", RegexOptions.CultureInvariant)]
    private static partial Regex StableIdRegex();

    public static bool IsValidStableId(string id) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 120 && StableIdRegex().IsMatch(id);

    public static bool IsSupportedV2Schema(string? schemaVersion) =>
        string.Equals(schemaVersion, SchemaVersionV2, StringComparison.Ordinal)
        || string.Equals(schemaVersion, SchemaVersionV21, StringComparison.Ordinal);

    public static string? NormalizeTopicScope(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope)) return null;
        var norm = scope.Trim().ToLowerInvariant();
        return AllowedTopicScopes.Contains(norm) ? norm : null;
    }

    public static void ValidateNodeId(
        string id,
        string path,
        HashSet<string> seenNodeIds,
        HashSet<string> seenSectionIds,
        List<string> errors,
        string kindLabel)
    {
        if (!IsValidStableId(id))
        {
            errors.Add($"{path}.id '{id}' must be 1–120 characters using letters, digits, '.', '_', ':', or '-'.");
        }

        if (!seenNodeIds.Add(id))
        {
            errors.Add($"Duplicate {kindLabel} id '{id}' within topic package.");
        }
        else if (seenSectionIds.Contains(id))
        {
            errors.Add($"Identifier '{id}' conflicts between a {kindLabel} and a learning section.");
        }
    }

    public static void ValidateSectionList(
        JsonElement sectionsEl,
        string parentPath,
        HashSet<string> allowedKinds,
        HashSet<string> seenNodeIds,
        HashSet<string> seenSectionIds,
        HashSet<string> seenBlockIds,
        HashSet<string> seenQuestionIds,
        List<string> assetKeys,
        ref int levelSectionCount,
        ref int totalSectionCount,
        ref int totalBlockCount,
        List<string> errors)
    {
        var secIdx = 0;
        foreach (var secEl in sectionsEl.EnumerateArray())
        {
            var secPath = $"{parentPath}.sections[{secIdx++}]";
            if (secEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{secPath} must be an object.");
                continue;
            }

            levelSectionCount++;
            totalSectionCount++;
            if (levelSectionCount > MaxSectionsPerLevel)
            {
                errors.Add($"{parentPath}: exceeds maximum of {MaxSectionsPerLevel} learning sections per difficulty level.");
                return;
            }

            LessonService.ValidateExactKeys(secEl, ["id", "kind", "title", "blocks"], secPath, errors);

            var secId = LessonService.RequireNonEmptyString(secEl, "id", secPath, errors);
            if (secId is not null)
            {
                if (!seenSectionIds.Add(secId))
                {
                    errors.Add($"Duplicate section id '{secId}' within topic package.");
                }
                else if (seenNodeIds.Contains(secId))
                {
                    errors.Add($"Identifier '{secId}' conflicts between a learning section and a chapter/subtopic.");
                }
            }

            var kind = LessonService.RequireNonEmptyString(secEl, "kind", secPath, errors);
            if (kind is not null && !allowedKinds.Contains(kind))
            {
                errors.Add($"{secPath}.kind '{kind}' is not supported.");
            }

            LessonService.RequireNonEmptyString(secEl, "title", secPath, errors);

            if (LessonService.TryGetArray(secEl, "blocks", secPath, minItems: 1, maxItems: null, errors, out var blocksEl))
            {
                var blkIdx = 0;
                foreach (var blkEl in blocksEl.EnumerateArray())
                {
                    var blkPath = $"{secPath}.blocks[{blkIdx++}]";
                    totalBlockCount++;
                    LessonService.ValidateBlock(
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

    public static void ValidateChapters(
        JsonElement chaptersEl,
        string levelPath,
        HashSet<string> allowedKinds,
        HashSet<string> seenNodeIds,
        HashSet<string> seenSectionIds,
        HashSet<string> seenBlockIds,
        HashSet<string> seenQuestionIds,
        List<string> assetKeys,
        ref int levelNodeCount,
        ref int levelSectionCount,
        ref int totalChapterCount,
        ref int totalSubtopicCount,
        ref int totalSectionCount,
        ref int totalBlockCount,
        List<string> errors)
    {
        if (chaptersEl.GetArrayLength() > MaxChaptersPerLevel)
        {
            errors.Add($"{levelPath}.chapters exceeds maximum of {MaxChaptersPerLevel} chapters per difficulty level.");
            return;
        }

        var chIdx = 0;
        foreach (var chEl in chaptersEl.EnumerateArray())
        {
            var chPath = $"{levelPath}.chapters[{chIdx++}]";
            if (chEl.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{chPath} must be an object.");
                continue;
            }

            levelNodeCount++;
            totalChapterCount++;
            if (levelNodeCount > MaxTotalNodesPerLevel)
            {
                errors.Add($"{levelPath}: exceeds maximum of {MaxTotalNodesPerLevel} chapter/subtopic nodes per difficulty level.");
                return;
            }

            ValidateHierarchyNode(
                nodeEl: chEl,
                nodePath: chPath,
                depth: 1,
                kindLabel: "chapter",
                ancestorIds: new HashSet<string>(StringComparer.Ordinal),
                allowedKinds: allowedKinds,
                seenNodeIds: seenNodeIds,
                seenSectionIds: seenSectionIds,
                seenBlockIds: seenBlockIds,
                seenQuestionIds: seenQuestionIds,
                assetKeys: assetKeys,
                levelNodeCount: ref levelNodeCount,
                levelSectionCount: ref levelSectionCount,
                totalSubtopicCount: ref totalSubtopicCount,
                totalSectionCount: ref totalSectionCount,
                totalBlockCount: ref totalBlockCount,
                errors: errors);
        }
    }

    private static void ValidateHierarchyNode(
        JsonElement nodeEl,
        string nodePath,
        int depth,
        string kindLabel,
        HashSet<string> ancestorIds,
        HashSet<string> allowedKinds,
        HashSet<string> seenNodeIds,
        HashSet<string> seenSectionIds,
        HashSet<string> seenBlockIds,
        HashSet<string> seenQuestionIds,
        List<string> assetKeys,
        ref int levelNodeCount,
        ref int levelSectionCount,
        ref int totalSubtopicCount,
        ref int totalSectionCount,
        ref int totalBlockCount,
        List<string> errors)
    {
        if (depth > MaxNestingDepth)
        {
            errors.Add($"{nodePath}: nesting depth {depth} exceeds maximum supported depth of {MaxNestingDepth}.");
            return;
        }

        LessonService.ValidateExactKeys(nodeEl, ["id", "title", "description", "sections", "subtopics"], nodePath, errors);

        var id = LessonService.RequireNonEmptyString(nodeEl, "id", nodePath, errors);
        if (id is not null)
        {
            if (ancestorIds.Contains(id))
            {
                errors.Add($"{nodePath}: circular hierarchy detected referencing ancestor id '{id}'.");
            }
            ValidateNodeId(id, nodePath, seenNodeIds, seenSectionIds, errors, kindLabel);
        }

        LessonService.RequireNonEmptyString(nodeEl, "title", nodePath, errors);

        if (nodeEl.TryGetProperty("description", out var descEl) && descEl.ValueKind != JsonValueKind.Null)
        {
            if (descEl.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{nodePath}.description must be a string when provided.");
            }
        }

        var hasDirectSections = false;
        var hasSubtopics = false;

        if (nodeEl.TryGetProperty("sections", out var secsEl) && secsEl.ValueKind != JsonValueKind.Null)
        {
            if (secsEl.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{nodePath}.sections must be an array.");
            }
            else if (secsEl.GetArrayLength() > 0)
            {
                hasDirectSections = true;
                ValidateSectionList(
                    secsEl, nodePath, allowedKinds,
                    seenNodeIds, seenSectionIds, seenBlockIds, seenQuestionIds, assetKeys,
                    ref levelSectionCount, ref totalSectionCount, ref totalBlockCount, errors);
            }
        }

        if (nodeEl.TryGetProperty("subtopics", out var subsEl) && subsEl.ValueKind != JsonValueKind.Null)
        {
            if (subsEl.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{nodePath}.subtopics must be an array.");
            }
            else if (subsEl.GetArrayLength() > 0)
            {
                hasSubtopics = true;
                if (subsEl.GetArrayLength() > MaxSubtopicsPerNode)
                {
                    errors.Add($"{nodePath}.subtopics exceeds maximum of {MaxSubtopicsPerNode} child subtopics.");
                }
                else
                {
                    var nextAncestors = new HashSet<string>(ancestorIds, StringComparer.Ordinal);
                    if (id is not null) nextAncestors.Add(id);

                    var subIdx = 0;
                    foreach (var subEl in subsEl.EnumerateArray())
                    {
                        var subPath = $"{nodePath}.subtopics[{subIdx++}]";
                        if (subEl.ValueKind != JsonValueKind.Object)
                        {
                            errors.Add($"{subPath} must be an object.");
                            continue;
                        }

                        levelNodeCount++;
                        totalSubtopicCount++;
                        if (levelNodeCount > MaxTotalNodesPerLevel)
                        {
                            errors.Add($"{nodePath}: exceeds maximum of {MaxTotalNodesPerLevel} chapter/subtopic nodes per difficulty level.");
                            return;
                        }

                        ValidateHierarchyNode(
                            nodeEl: subEl,
                            nodePath: subPath,
                            depth: depth + 1,
                            kindLabel: "subtopic",
                            ancestorIds: nextAncestors,
                            allowedKinds: allowedKinds,
                            seenNodeIds: seenNodeIds,
                            seenSectionIds: seenSectionIds,
                            seenBlockIds: seenBlockIds,
                            seenQuestionIds: seenQuestionIds,
                            assetKeys: assetKeys,
                            levelNodeCount: ref levelNodeCount,
                            levelSectionCount: ref levelSectionCount,
                            totalSubtopicCount: ref totalSubtopicCount,
                            totalSectionCount: ref totalSectionCount,
                            totalBlockCount: ref totalBlockCount,
                            errors: errors);
                    }
                }
            }
        }

        if (!hasDirectSections && !hasSubtopics)
        {
            errors.Add($"{nodePath} ({kindLabel}) must contain at least one learning section or child subtopic.");
        }
    }

    public static List<FlattenedLessonSection> FlattenLevelSections(JsonElement levelEl)
    {
        var result = new List<FlattenedLessonSection>();
        if (levelEl.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        // Direct sections at level root (focused topics & hybrid intro sections)
        if (levelEl.TryGetProperty("sections", out var directSecs) && directSecs.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in directSecs.EnumerateArray())
            {
                AddFlattenedSection(sec, [], [], result);
            }
        }

        // Hierarchical chapters -> subtopics -> nested subtopics -> sections
        if (levelEl.TryGetProperty("chapters", out var chaptersEl) && chaptersEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var ch in chaptersEl.EnumerateArray())
            {
                FlattenNode(ch, [], [], result);
            }
        }

        return result;
    }

    private static void FlattenNode(
        JsonElement nodeEl,
        IReadOnlyList<string> parentIds,
        IReadOnlyList<string> parentTitles,
        List<FlattenedLessonSection> result)
    {
        if (nodeEl.ValueKind != JsonValueKind.Object) return;
        var id = nodeEl.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString()?.Trim() : null;
        var title = nodeEl.TryGetProperty("title", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()?.Trim() : null;
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) return;

        var currentIds = new List<string>(parentIds) { id };
        var currentTitles = new List<string>(parentTitles) { title };

        if (nodeEl.TryGetProperty("sections", out var secsEl) && secsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in secsEl.EnumerateArray())
            {
                AddFlattenedSection(sec, currentIds, currentTitles, result);
            }
        }

        if (nodeEl.TryGetProperty("subtopics", out var subsEl) && subsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var sub in subsEl.EnumerateArray())
            {
                FlattenNode(sub, currentIds, currentTitles, result);
            }
        }
    }

    private static void AddFlattenedSection(
        JsonElement secEl,
        IReadOnlyList<string> ancestorIds,
        IReadOnlyList<string> ancestorTitles,
        List<FlattenedLessonSection> result)
    {
        if (secEl.ValueKind != JsonValueKind.Object) return;
        var secId = secEl.TryGetProperty("id", out var sidProp) && sidProp.ValueKind == JsonValueKind.String ? sidProp.GetString()?.Trim() : null;
        var secKind = secEl.TryGetProperty("kind", out var skProp) && skProp.ValueKind == JsonValueKind.String ? skProp.GetString()?.Trim() : null;
        var secTitle = secEl.TryGetProperty("title", out var stProp) && stProp.ValueKind == JsonValueKind.String ? stProp.GetString()?.Trim() : null;
        if (string.IsNullOrEmpty(secId) || string.IsNullOrEmpty(secTitle)) return;

        var hierarchyPath = ancestorTitles.Count > 0
            ? string.Join(HierarchySeparator, ancestorTitles)
            : null;

        result.Add(new FlattenedLessonSection(
            SectionId: secId,
            Kind: secKind,
            Title: secTitle,
            AncestorIds: ancestorIds.ToArray(),
            AncestorTitles: ancestorTitles.ToArray(),
            HierarchyPath: hierarchyPath,
            Element: secEl));
    }

    public static (string? Title, string? HierarchyPath) FindSection(
        string documentJson,
        string? difficultyLevel,
        string sectionId)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (!doc.RootElement.TryGetProperty("levels", out var levelsEl) || levelsEl.ValueKind != JsonValueKind.Array)
            {
                // Universal Schema V3.0 (root-level sections/chapters, no difficulty levels)
                var universalSections = FlattenLevelSections(doc.RootElement);
                var uMatch = universalSections.FirstOrDefault(s => string.Equals(s.SectionId, sectionId, StringComparison.Ordinal));
                return uMatch is not null ? (uMatch.Title, uMatch.HierarchyPath) : (null, null);
            }

            foreach (var lvl in levelsEl.EnumerateArray())
            {
                if (lvl.ValueKind != JsonValueKind.Object) continue;
                var lvlName = lvl.TryGetProperty("level", out var lp) ? lp.GetString() : null;
                if (!string.IsNullOrEmpty(difficultyLevel)
                    && !string.Equals(lvlName, difficultyLevel, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var flattened = FlattenLevelSections(lvl);
                var match = flattened.FirstOrDefault(s => string.Equals(s.SectionId, sectionId, StringComparison.Ordinal));
                if (match is not null)
                {
                    return (match.Title, match.HierarchyPath);
                }
            }
        }
        catch
        {
            // Ignore malformed JSON gracefully
        }

        return (null, null);
    }

    public static int CountLevelSections(string documentJson, string difficultyLevel)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (!doc.RootElement.TryGetProperty("levels", out var levelsEl) || levelsEl.ValueKind != JsonValueKind.Array)
            {
                return FlattenLevelSections(doc.RootElement).Count;
            }

            foreach (var lvl in levelsEl.EnumerateArray())
            {
                if (lvl.ValueKind != JsonValueKind.Object) continue;
                var lvlName = lvl.TryGetProperty("level", out var lp) ? lp.GetString() : null;
                if (!string.Equals(lvlName, difficultyLevel, StringComparison.OrdinalIgnoreCase)) continue;
                return FlattenLevelSections(lvl).Count;
            }
        }
        catch
        {
            // Ignore malformed JSON gracefully
        }

        return 0;
    }

    /// <summary>
    /// Computes aggregated progress strictly from unique leaf learning sections (never double-counting parents and children).
    /// </summary>
    public static HierarchyProgressDto ComputeLevelProgress(
        string documentJson,
        string difficultyLevel,
        IReadOnlySet<string> completedSectionIds)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (!doc.RootElement.TryGetProperty("levels", out var levelsEl) || levelsEl.ValueKind != JsonValueKind.Array)
            {
                // Universal Schema V3.0 (root-level sections/chapters, no difficulty levels)
                return ComputeContainerProgress(doc.RootElement, completedSectionIds);
            }

            foreach (var lvl in levelsEl.EnumerateArray())
            {
                if (lvl.ValueKind != JsonValueKind.Object) continue;
                var lvlName = lvl.TryGetProperty("level", out var lp) ? lp.GetString() : null;
                if (!string.Equals(lvlName, difficultyLevel, StringComparison.OrdinalIgnoreCase)) continue;

                return ComputeContainerProgress(lvl, completedSectionIds);
            }
        }
        catch
        {
            // Ignore malformed JSON gracefully
        }

        return new HierarchyProgressDto(0, 0, 0, []);
    }

    private static HierarchyProgressDto ComputeContainerProgress(
        JsonElement containerEl,
        IReadOnlySet<string> completedSectionIds)
    {
        var flattened = FlattenLevelSections(containerEl);
        var uniqueIds = flattened.Select(s => s.SectionId).Distinct(StringComparer.Ordinal).ToList();
        var total = uniqueIds.Count;
        var completed = uniqueIds.Count(completedSectionIds.Contains);
        var pct = total > 0 ? (int)Math.Round(completed * 100.0 / total) : 0;

        var nodeProgress = new List<HierarchyNodeProgressDto>();
        if (containerEl.TryGetProperty("chapters", out var chaptersEl) && chaptersEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var ch in chaptersEl.EnumerateArray())
            {
                AggregateNodeProgress(ch, "chapter", completedSectionIds, nodeProgress);
            }
        }

        return new HierarchyProgressDto(total, completed, Math.Clamp(pct, 0, 100), nodeProgress);
    }

    private static HashSet<string> AggregateNodeProgress(
        JsonElement nodeEl,
        string nodeType,
        IReadOnlySet<string> completedSectionIds,
        List<HierarchyNodeProgressDto> output)
    {
        var leafSectionIds = new HashSet<string>(StringComparer.Ordinal);
        if (nodeEl.ValueKind != JsonValueKind.Object) return leafSectionIds;

        var id = nodeEl.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString()?.Trim() : null;
        var title = nodeEl.TryGetProperty("title", out var tEl) && tEl.ValueKind == JsonValueKind.String ? tEl.GetString()?.Trim() : null;

        if (nodeEl.TryGetProperty("sections", out var secsEl) && secsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var sec in secsEl.EnumerateArray())
            {
                if (sec.ValueKind == JsonValueKind.Object
                    && sec.TryGetProperty("id", out var sidEl)
                    && sidEl.ValueKind == JsonValueKind.String)
                {
                    var sid = sidEl.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(sid))
                    {
                        leafSectionIds.Add(sid);
                    }
                }
            }
        }

        if (nodeEl.TryGetProperty("subtopics", out var subsEl) && subsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var sub in subsEl.EnumerateArray())
            {
                var childLeaves = AggregateNodeProgress(sub, "subtopic", completedSectionIds, output);
                foreach (var cid in childLeaves)
                {
                    leafSectionIds.Add(cid);
                }
            }
        }

        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(title))
        {
            var total = leafSectionIds.Count;
            var completed = leafSectionIds.Count(completedSectionIds.Contains);
            var pct = total > 0 ? (int)Math.Round(completed * 100.0 / total) : 0;
            output.Add(new HierarchyNodeProgressDto(id, title, nodeType, total, completed, Math.Clamp(pct, 0, 100)));
        }

        return leafSectionIds;
    }

    public static string? ExtractTopicScope(string documentJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(documentJson);
            if (doc.RootElement.TryGetProperty("topicScope", out var el) && el.ValueKind == JsonValueKind.String)
            {
                return NormalizeTopicScope(el.GetString());
            }
        }
        catch
        {
            // Ignore malformed JSON
        }
        return null;
    }
}

public sealed record FlattenedLessonSection(
    string SectionId,
    string? Kind,
    string Title,
    IReadOnlyList<string> AncestorIds,
    IReadOnlyList<string> AncestorTitles,
    string? HierarchyPath,
    JsonElement Element);

public sealed record HierarchyNodeProgressDto(
    string NodeId,
    string Title,
    string NodeType,
    int TotalSections,
    int CompletedSections,
    int ProgressPercent);

public sealed record HierarchyProgressDto(
    int TotalSections,
    int CompletedSections,
    int ProgressPercent,
    IReadOnlyList<HierarchyNodeProgressDto> Nodes);
