using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
using Override.Api.Lessons;
using Override.Api.Library;

namespace Override.Api.Search;

public static partial class SearchService
{
    public const int MaxQueryLength = 200;
    public const int DefaultPageSize = 15;
    public const int MaxPageSize = 50;
    public const int SnippetLength = 220;

    /// <summary>
    /// Removes all search index rows for a topic (used on unpublish, archive, or delete).
    /// Does not call SaveChanges if caller manages the transaction/save, unless saveChanges is true.
    /// </summary>
    public static async Task RemoveTopicEntriesAsync(
        OverrideDbContext dbContext,
        string topicId,
        CancellationToken cancellationToken,
        bool saveChanges = false)
    {
        var existing = await dbContext.LessonSearchEntries
            .Where(e => e.TopicId == topicId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            dbContext.LessonSearchEntries.RemoveRange(existing);
            if (saveChanges)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    /// <summary>
    /// Rebuilds search index entries for a single topic based on its current active published lesson
    /// and active/non-archived status. Strictly excludes mandatory assessment answer keys and personal notes.
    /// </summary>
    public static async Task SyncTopicAsync(
        OverrideDbContext dbContext,
        string topicId,
        CancellationToken cancellationToken,
        bool saveChanges = true)
    {
        var existing = await dbContext.LessonSearchEntries
            .Where(e => e.TopicId == topicId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            dbContext.LessonSearchEntries.RemoveRange(existing);
        }

        var topic = await dbContext.CatalogNodes
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);

        if (topic is null || !topic.IsActiveLibrary || topic.IsArchived || topic.IsContentDeleted)
        {
            if (saveChanges && existing.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            return;
        }

        var lesson = await dbContext.Lessons
            .AsNoTracking()
            .FirstOrDefaultAsync(
                l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished,
                cancellationToken);

        if (lesson is null)
        {
            if (saveChanges && existing.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            return;
        }

        // Resolve category and collection names cleanly and ensure neither ancestor is archived.
        string? categoryId = topic.CategoryId;
        string? categoryName = topic.LearningTrack;
        string? collectionId = null;
        string? collectionName = topic.ModuleName;

        if (!string.IsNullOrEmpty(topic.ParentId))
        {
            var parent = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == topic.ParentId, cancellationToken);

            if (parent is not null)
            {
                if (parent.IsArchived)
                {
                    if (saveChanges && existing.Count > 0)
                    {
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                    return;
                }

                if (string.Equals(parent.NodeType, CatalogNodeTypes.Module, StringComparison.Ordinal))
                {
                    collectionId = parent.Id;
                    collectionName = parent.Name;
                    categoryId ??= parent.ParentId;
                }
                else if (string.Equals(parent.NodeType, CatalogNodeTypes.Track, StringComparison.Ordinal))
                {
                    categoryId ??= parent.Id;
                    categoryName = parent.Name;
                }
            }
        }

        if (!string.IsNullOrEmpty(categoryId))
        {
            var category = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == categoryId, cancellationToken);
            if (category is not null)
            {
                if (category.IsArchived)
                {
                    if (saveChanges && existing.Count > 0)
                    {
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                    return;
                }
                categoryName = category.Name;
            }
        }

        var entries = BuildEntries(topic, lesson, categoryId, categoryName, collectionId, collectionName);
        if (entries.Count > 0)
        {
            dbContext.LessonSearchEntries.AddRange(entries);
        }

        if (saveChanges)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Rebuilds the entire search index for all currently active, published, non-archived topics.
    /// </summary>
    public static async Task<int> RebuildAllAsync(
        OverrideDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var publishedTopicIds = await dbContext.Lessons
            .AsNoTracking()
            .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
            .Select(l => l.TopicId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var staleTopicIds = await dbContext.LessonSearchEntries
            .AsNoTracking()
            .Select(e => e.TopicId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var allTopicIds = publishedTopicIds
            .Union(staleTopicIds, StringComparer.Ordinal)
            .ToList();

        foreach (var topicId in allTopicIds)
        {
            await SyncTopicAsync(dbContext, topicId, cancellationToken, saveChanges: false);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await dbContext.LessonSearchEntries.AsNoTracking().CountAsync(cancellationToken);
    }

    public static List<LessonSearchEntry> BuildEntries(
        CatalogNode topic,
        Lesson lesson,
        string? categoryId,
        string? categoryName,
        string? collectionId,
        string? collectionName)
    {
        var now = DateTimeOffset.UtcNow;
        var entries = new List<LessonSearchEntry>();
        var tags = new HashSet<string>(KnowledgeLibraryService.ParseTags(topic.TagsJson), StringComparer.OrdinalIgnoreCase);
        string? docDescription = topic.Description ?? topic.LearningObjectives;

        using var doc = JsonDocument.Parse(lesson.DocumentJson);
        var root = doc.RootElement;

        if (root.TryGetProperty("tags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in tagsEl.EnumerateArray())
            {
                var tv = t.GetString()?.Trim();
                if (!string.IsNullOrEmpty(tv))
                {
                    tags.Add(tv);
                }
            }
        }

        if (string.IsNullOrWhiteSpace(docDescription)
            && root.TryGetProperty("description", out var descEl)
            && descEl.ValueKind == JsonValueKind.String)
        {
            docDescription = descEl.GetString()?.Trim();
        }

        var tagsText = tags.Count > 0 ? string.Join(", ", tags) : null;

        // Topic-level entry for exact/partial title, tag, and description discovery
        entries.Add(new LessonSearchEntry
        {
            Id = Guid.NewGuid(),
            TopicId = topic.Id,
            LessonId = lesson.Id,
            LessonRevision = lesson.Revision,
            EntryType = SearchEntryTypes.Topic,
            DifficultyLevel = null,
            SectionId = null,
            SectionKind = null,
            SectionTitle = null,
            TopicTitle = topic.Name,
            TopicDescription = docDescription,
            CategoryId = categoryId,
            CategoryName = categoryName,
            CollectionId = collectionId,
            CollectionName = collectionName,
            TagsText = tagsText,
            ObjectivesText = null,
            BodyText = docDescription ?? string.Empty,
            SearchOrder = 0,
            UpdatedAtUtc = now
        });

        if (!root.TryGetProperty("levels", out var levelsEl) || levelsEl.ValueKind != JsonValueKind.Array)
        {
            // Universal Schema V3.0 (root-level sections, chapters, and concepts/subtopics without difficulty levels)
            var universalSections = LessonHierarchy.FlattenLevelSections(root);
            var universalOrder = 1;
            foreach (var flat in universalSections)
            {
                var bodySb = new StringBuilder();
                if (!string.IsNullOrEmpty(flat.HierarchyPath))
                {
                    bodySb.Append(flat.HierarchyPath).Append(' ');
                }
                if (flat.Element.TryGetProperty("blocks", out var blocksEl) && blocksEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var blk in blocksEl.EnumerateArray())
                    {
                        ExtractBlockText(blk, bodySb);
                    }
                }

                var bodyText = NormalizeWhitespace(bodySb.ToString());

                entries.Add(new LessonSearchEntry
                {
                    Id = Guid.NewGuid(),
                    TopicId = topic.Id,
                    LessonId = lesson.Id,
                    LessonRevision = lesson.Revision,
                    EntryType = SearchEntryTypes.Section,
                    DifficultyLevel = null,
                    SectionId = flat.SectionId,
                    SectionKind = flat.Kind,
                    SectionTitle = flat.Title,
                    HierarchyPath = flat.HierarchyPath is not null && flat.HierarchyPath.Length > 1000
                        ? flat.HierarchyPath[..1000]
                        : flat.HierarchyPath,
                    TopicTitle = topic.Name,
                    TopicDescription = docDescription,
                    CategoryId = categoryId,
                    CategoryName = categoryName,
                    CollectionId = collectionId,
                    CollectionName = collectionName,
                    TagsText = tagsText,
                    ObjectivesText = null,
                    BodyText = bodyText,
                    SearchOrder = universalOrder++,
                    UpdatedAtUtc = now
                });
            }

            return entries;
        }

        var order = 1;
        foreach (var levelEl in levelsEl.EnumerateArray())
        {
            if (levelEl.ValueKind != JsonValueKind.Object) continue;
            var levelName = levelEl.TryGetProperty("level", out var lvlProp) ? lvlProp.GetString()?.Trim().ToLowerInvariant() : null;
            if (string.IsNullOrEmpty(levelName)) continue;

            // Collect objectives for this difficulty level (excluded from assessment!)
            var objectivesSb = new StringBuilder();
            if (levelEl.TryGetProperty("objectives", out var objEl) && objEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var objItem in objEl.EnumerateArray())
                {
                    var objText = objItem.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(objText))
                    {
                        if (objectivesSb.Length > 0) objectivesSb.Append(" | ");
                        objectivesSb.Append(objText);
                    }
                }
            }

            var objectivesText = objectivesSb.Length > 0 ? objectivesSb.ToString() : null;

            var flattenedSections = LessonHierarchy.FlattenLevelSections(levelEl);
            foreach (var flat in flattenedSections)
            {
                var bodySb = new StringBuilder();
                if (!string.IsNullOrEmpty(flat.HierarchyPath))
                {
                    bodySb.Append(flat.HierarchyPath).Append(' ');
                }
                if (flat.Element.TryGetProperty("blocks", out var blocksEl) && blocksEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var blk in blocksEl.EnumerateArray())
                    {
                        ExtractBlockText(blk, bodySb);
                    }
                }

                var bodyText = NormalizeWhitespace(bodySb.ToString());

                entries.Add(new LessonSearchEntry
                {
                    Id = Guid.NewGuid(),
                    TopicId = topic.Id,
                    LessonId = lesson.Id,
                    LessonRevision = lesson.Revision,
                    EntryType = SearchEntryTypes.Section,
                    DifficultyLevel = levelName,
                    SectionId = flat.SectionId,
                    SectionKind = flat.Kind,
                    SectionTitle = flat.Title,
                    HierarchyPath = flat.HierarchyPath is not null && flat.HierarchyPath.Length > 1000
                        ? flat.HierarchyPath[..1000]
                        : flat.HierarchyPath,
                    TopicTitle = topic.Name,
                    TopicDescription = docDescription,
                    CategoryId = categoryId,
                    CategoryName = categoryName,
                    CollectionId = collectionId,
                    CollectionName = collectionName,
                    TagsText = tagsText,
                    ObjectivesText = objectivesText,
                    BodyText = bodyText,
                    SearchOrder = order++,
                    UpdatedAtUtc = now
                });
            }
        }

        return entries;
    }

    /// <summary>
    /// Extracts searchable text from a content block.
    /// Explicitly ignores mandatory assessment answer keys, correctIndex, and explanation fields on mcq blocks.
    /// </summary>
    private static void ExtractBlockText(JsonElement block, StringBuilder sb)
    {
        if (block.ValueKind != JsonValueKind.Object) return;
        var type = block.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
        if (string.IsNullOrEmpty(type)) return;

        switch (type)
        {
            case "markdown":
                AppendProp(block, "text", sb, stripMarkdown: true);
                break;

            case "code":
                AppendProp(block, "language", sb);
                AppendProp(block, "code", sb);
                AppendProp(block, "explanation", sb, stripMarkdown: true);
                AppendProp(block, "runInstructions", sb);
                break;

            case "mermaid":
                AppendProp(block, "description", sb);
                break;

            case "exercise":
                AppendProp(block, "scenario", sb, stripMarkdown: true);
                AppendStringArrayProp(block, "requirements", sb);
                AppendStringArrayProp(block, "hints", sb);
                AppendProp(block, "solution", sb, stripMarkdown: true);
                break;

            case "interview":
                AppendProp(block, "question", sb, stripMarkdown: true);
                AppendProp(block, "answer", sb, stripMarkdown: true);
                break;

            case "flashcard":
                AppendProp(block, "front", sb, stripMarkdown: true);
                AppendProp(block, "back", sb, stripMarkdown: true);
                break;

            case "pdf":
                AppendProp(block, "title", sb);
                break;

            case "callout":
                AppendProp(block, "title", sb);
                AppendProp(block, "text", sb, stripMarkdown: true);
                break;

            case "mcq":
            case "inlineQuiz":
                // Only index the question stem text if present; NEVER index correctIndex or explanation!
                if (block.TryGetProperty("question", out var qObj) && qObj.ValueKind == JsonValueKind.Object)
                {
                    AppendProp(qObj, "question", sb);
                }
                break;

            default:
                break;
        }
    }

    private static void AppendProp(JsonElement obj, string propName, StringBuilder sb, bool stripMarkdown = false)
    {
        if (obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String)
        {
            var val = el.GetString();
            if (!string.IsNullOrWhiteSpace(val))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(stripMarkdown ? StripMarkdownSyntax(val) : val.Trim());
            }
        }
    }

    private static void AppendStringArrayProp(JsonElement obj, string propName, StringBuilder sb)
    {
        if (obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var val = item.GetString();
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        if (sb.Length > 0) sb.Append('\n');
                        sb.Append(val.Trim());
                    }
                }
            }
        }
    }

    private static string StripMarkdownSyntax(string text)
    {
        // Preserve technical symbols like C#, .NET, HTTP/2, OAuth 2.0, IAsyncEnumerable.
        var s = MarkdownFenceRegex().Replace(text, " ");
        s = MarkdownLinkRegex().Replace(s, "$1");
        s = MarkdownHeadingRegex().Replace(s, "");
        return s.Trim();
    }

    private static string NormalizeWhitespace(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        return MultiWhitespaceRegex().Replace(input, " ").Trim();
    }

    public static string[] TokenizeQuery(string rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery)) return [];
        var trimmed = rawQuery.Trim();
        if (trimmed.Length > MaxQueryLength) trimmed = trimmed[..MaxQueryLength];

        // Keep technical characters (#, ., /, +, -) inside tokens so C#, .NET, OAuth 2.0, HTTP/2 stay intact.
        return trimmed
            .Split([' ', '\t', '\r', '\n', ',', ';', ':', '(', ')', '[', ']', '"', '\''], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();
    }

    public static async Task<GlobalTopicSearchResponse> SearchTopicsAsync(
        OverrideDbContext dbContext,
        string rawQuery,
        string? categoryId,
        string? difficulty,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);
        var normalizedQuery = (rawQuery ?? string.Empty).Trim();
        if (normalizedQuery.Length > MaxQueryLength)
        {
            normalizedQuery = normalizedQuery[..MaxQueryLength];
        }

        var tokens = TokenizeQuery(normalizedQuery);
        if (tokens.Length == 0)
        {
            return new GlobalTopicSearchResponse(normalizedQuery, [], 0, safePage, safePageSize);
        }

        var diffFilter = NormalizeDifficulty(difficulty);
        var catFilter = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId.Trim();

        if (dbContext.Database.IsNpgsql())
        {
            return await SearchTopicsPostgresAsync(
                dbContext,
                normalizedQuery,
                tokens,
                catFilter,
                diffFilter,
                safePage,
                safePageSize,
                cancellationToken);
        }

        // Non-Npgsql fallback (EF Core InMemory unit/integration tests)
        var allowedMap = await (
            from n in dbContext.CatalogNodes.AsNoTracking()
            join l in dbContext.Lessons.AsNoTracking() on n.Id equals l.TopicId
            where n.IsActiveLibrary
                  && !n.IsArchived
                  && l.Status == LessonStatuses.Published
                  && l.IsActivePublished
            select new { n.Id, LessonId = l.Id, l.Revision }
        ).ToDictionaryAsync(x => x.Id, StringComparer.Ordinal, cancellationToken);

        var baseQuery = dbContext.LessonSearchEntries.AsNoTracking();
        if (catFilter is not null)
        {
            baseQuery = baseQuery.Where(e => e.CategoryId == catFilter);
        }
        if (diffFilter is not null)
        {
            baseQuery = baseQuery.Where(e => e.EntryType == SearchEntryTypes.Topic || e.DifficultyLevel == diffFilter);
        }

        var allRows = await baseQuery.ToListAsync(cancellationToken);
        var candidates = allRows
            .Where(e => allowedMap.TryGetValue(e.TopicId, out var allowed)
                        && e.LessonId == allowed.LessonId
                        && e.LessonRevision == allowed.Revision
                        && MatchesAllOrPhrase(e, normalizedQuery, tokens))
            .ToList();

        var scored = candidates
            .Select(entry =>
            {
                var (score, matchSource) = ScoreTopicEntry(entry, normalizedQuery, tokens);
                return new { Entry = entry, Score = score, MatchSource = matchSource };
            })
            .Where(x => x.Score > 0)
            .ToList();

        var grouped = scored
            .GroupBy(x => x.Entry.TopicId, StringComparer.Ordinal)
            .Select(group =>
            {
                var topicEntry = group.FirstOrDefault(x => x.Entry.EntryType == SearchEntryTypes.Topic)?.Entry
                                 ?? group.First().Entry;
                var best = group.OrderByDescending(x => x.Score).First();
                var tags = string.IsNullOrWhiteSpace(topicEntry.TagsText)
                    ? []
                    : topicEntry.TagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                return new GlobalTopicSearchItemDto(
                    TopicId: topicEntry.TopicId,
                    TopicTitle: topicEntry.TopicTitle,
                    TopicDescription: topicEntry.TopicDescription,
                    CategoryId: topicEntry.CategoryId,
                    CategoryName: topicEntry.CategoryName,
                    CollectionId: topicEntry.CollectionId,
                    CollectionName: topicEntry.CollectionName,
                    Tags: tags,
                    LessonRevision: topicEntry.LessonRevision,
                    BestScore: best.Score,
                    TopMatchSource: best.MatchSource);
            })
            .OrderByDescending(g => g.BestScore)
            .ThenBy(g => g.TopicTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var pagedItems = grouped
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToList();

        return new GlobalTopicSearchResponse(
            Query: normalizedQuery,
            Items: pagedItems,
            TotalTopics: grouped.Count,
            Page: safePage,
            PageSize: safePageSize);
    }

    private static async Task<GlobalTopicSearchResponse> SearchTopicsPostgresAsync(
        OverrideDbContext dbContext,
        string normalizedQuery,
        string[] tokens,
        string? categoryId,
        string? difficulty,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var phrasePattern = $"%{EscapeLike(normalizedQuery)}%";
        var tokenPatterns = tokens.Select(t => $"%{EscapeLike(t)}%").ToArray();

        // Restrict strictly to active, non-archived topics with their current active published lesson revision.
        var query =
            from e in dbContext.LessonSearchEntries.AsNoTracking()
            join n in dbContext.CatalogNodes.AsNoTracking() on e.TopicId equals n.Id
            join l in dbContext.Lessons.AsNoTracking() on e.LessonId equals l.Id
            where n.IsActiveLibrary
                  && !n.IsArchived
                  && l.Status == LessonStatuses.Published
                  && l.IsActivePublished
                  && e.LessonRevision == l.Revision
            select e;

        if (categoryId is not null)
        {
            query = query.Where(e => e.CategoryId == categoryId);
        }
        if (difficulty is not null)
        {
            query = query.Where(e => e.EntryType == SearchEntryTypes.Topic || e.DifficultyLevel == difficulty);
        }

        // Server-side match predicate (accelerated by pg_trgm GIN indexes).
        if (tokenPatterns.Length == 1)
        {
            var p = tokenPatterns[0];
            query = query.Where(e =>
                EF.Functions.ILike(e.TopicTitle, p)
                || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, p))
                || (e.TagsText != null && EF.Functions.ILike(e.TagsText, p))
                || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, p))
                || (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, p))
                || (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, p))
                || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, p))
                || EF.Functions.ILike(e.BodyText, p));
        }
        else
        {
            var first = tokenPatterns[0];
            var second = tokenPatterns[1];
            query = query.Where(e =>
                EF.Functions.ILike(e.TopicTitle, phrasePattern)
                || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, phrasePattern))
                || (e.TagsText != null && EF.Functions.ILike(e.TagsText, phrasePattern))
                || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, phrasePattern))
                || (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, phrasePattern))
                || (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, phrasePattern))
                || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, phrasePattern))
                || EF.Functions.ILike(e.BodyText, phrasePattern)
                || (
                    (EF.Functions.ILike(e.TopicTitle, first)
                     || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, first))
                     || (e.TagsText != null && EF.Functions.ILike(e.TagsText, first))
                     || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, first))
                     || (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, first))
                     || (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, first))
                     || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, first))
                     || EF.Functions.ILike(e.BodyText, first))
                    &&
                    (EF.Functions.ILike(e.TopicTitle, second)
                     || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, second))
                     || (e.TagsText != null && EF.Functions.ILike(e.TagsText, second))
                     || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, second))
                     || (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, second))
                     || (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, second))
                     || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, second))
                     || EF.Functions.ILike(e.BodyText, second))
                ));
        }

        // Aggregate and rank strictly by unique TopicId on the PostgreSQL server before pagination.
        // Priority: 1. Exact title (1000) 2. Partial title (700) 3. Tag/Description (500/480) 4. Section title (350) 5. Content (150)
        var exactTitle = EscapeLike(normalizedQuery);
        var aggregated = query
            .GroupBy(e => new { e.TopicId, e.TopicTitle })
            .Select(g => new
            {
                g.Key.TopicId,
                g.Key.TopicTitle,
                BestScore = g.Max(e =>
                    EF.Functions.ILike(e.TopicTitle, exactTitle) ? 1000
                    : EF.Functions.ILike(e.TopicTitle, phrasePattern) ? 700
                    : (e.TagsText != null && EF.Functions.ILike(e.TagsText, phrasePattern)) ? 520
                    : (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, phrasePattern)) ? 480
                    : (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, phrasePattern)) ? 340
                    : (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, phrasePattern)) ? 180
                    : (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, phrasePattern)) ? 180
                    : (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, phrasePattern)) ? 160
                    : EF.Functions.ILike(e.BodyText, phrasePattern) ? 150
                    : 100)
            });

        var totalTopics = await aggregated.CountAsync(cancellationToken);
        if (totalTopics == 0)
        {
            return new GlobalTopicSearchResponse(normalizedQuery, [], 0, page, pageSize);
        }

        var pageRows = await aggregated
            .OrderByDescending(g => g.BestScore)
            .ThenBy(g => g.TopicTitle)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var pageTopicIds = pageRows.Select(r => r.TopicId).ToList();
        var topicEntries = await dbContext.LessonSearchEntries
            .AsNoTracking()
            .Where(e => pageTopicIds.Contains(e.TopicId) && e.EntryType == SearchEntryTypes.Topic)
            .ToDictionaryAsync(e => e.TopicId, StringComparer.Ordinal, cancellationToken);

        var items = new List<GlobalTopicSearchItemDto>(pageRows.Count);
        foreach (var row in pageRows)
        {
            if (!topicEntries.TryGetValue(row.TopicId, out var topicEntry))
            {
                continue;
            }

            var tags = string.IsNullOrWhiteSpace(topicEntry.TagsText)
                ? []
                : topicEntry.TagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var topSource = row.BestScore >= 1000 ? "title-exact"
                : row.BestScore >= 650 ? "title"
                : row.BestScore >= 520 ? "tag"
                : row.BestScore >= 440 ? "description"
                : row.BestScore >= 260 ? "section-title"
                : row.BestScore >= 160 ? "objective"
                : "content";

            items.Add(new GlobalTopicSearchItemDto(
                TopicId: topicEntry.TopicId,
                TopicTitle: topicEntry.TopicTitle,
                TopicDescription: topicEntry.TopicDescription,
                CategoryId: topicEntry.CategoryId,
                CategoryName: topicEntry.CategoryName,
                CollectionId: topicEntry.CollectionId,
                CollectionName: topicEntry.CollectionName,
                Tags: tags,
                LessonRevision: topicEntry.LessonRevision,
                BestScore: row.BestScore,
                TopMatchSource: topSource));
        }

        return new GlobalTopicSearchResponse(
            Query: normalizedQuery,
            Items: items,
            TotalTopics: totalTopics,
            Page: page,
            PageSize: pageSize);
    }

    /// <summary>
    /// Searches strictly within a single topic and its active published lesson revision.
    /// Returns null if the topic does not exist, is archived/inactive, or has no active published lesson.
    /// </summary>
    public static async Task<TopicSearchResponse?> SearchWithinTopicAsync(
        OverrideDbContext dbContext,
        string topicId,
        string rawQuery,
        string? difficulty,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safeTopicId = (topicId ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(safeTopicId))
        {
            return null;
        }

        var activeLesson = await (
            from n in dbContext.CatalogNodes.AsNoTracking()
            join l in dbContext.Lessons.AsNoTracking() on n.Id equals l.TopicId
            where n.Id == safeTopicId
                  && n.IsActiveLibrary
                  && !n.IsArchived
                  && l.Status == LessonStatuses.Published
                  && l.IsActivePublished
            select new { l.Id, l.Revision, l.SchemaVersion }
        ).FirstOrDefaultAsync(cancellationToken);

        if (activeLesson is null)
        {
            return null;
        }

        var isUniversal = string.Equals(activeLesson.SchemaVersion, "3.0", StringComparison.Ordinal);
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);
        var normalizedQuery = (rawQuery ?? string.Empty).Trim();
        if (normalizedQuery.Length > MaxQueryLength)
        {
            normalizedQuery = normalizedQuery[..MaxQueryLength];
        }

        var diffFilter = isUniversal ? null : NormalizeDifficulty(difficulty);
        var tokens = TokenizeQuery(normalizedQuery);
        if (tokens.Length == 0)
        {
            return new TopicSearchResponse(safeTopicId, normalizedQuery, diffFilter, activeLesson.Revision, [], 0, safePage, safePageSize);
        }

        // Strict server-side topic, active lesson, active revision, and difficulty filter BEFORE ranking & pagination.
        var query = dbContext.LessonSearchEntries
            .AsNoTracking()
            .Where(e => e.TopicId == safeTopicId
                        && e.LessonId == activeLesson.Id
                        && e.LessonRevision == activeLesson.Revision
                        && e.EntryType == SearchEntryTypes.Section);

        if (diffFilter is not null)
        {
            query = query.Where(e => e.DifficultyLevel == diffFilter);
        }

        List<LessonSearchEntry> candidates;
        if (dbContext.Database.IsNpgsql())
        {
            var phrasePattern = $"%{EscapeLike(normalizedQuery)}%";
            var tokenPatterns = tokens.Select(t => $"%{EscapeLike(t)}%").ToArray();

            if (tokenPatterns.Length == 1)
            {
                var p = tokenPatterns[0];
                candidates = await query
                    .Where(e =>
                        (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, p))
                        || (e.HierarchyPath != null && EF.Functions.ILike(e.HierarchyPath, p))
                        || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, p))
                        || EF.Functions.ILike(e.BodyText, p))
                    .ToListAsync(cancellationToken);
            }
            else
            {
                var first = tokenPatterns[0];
                var second = tokenPatterns[1];
                var broad = await query
                    .Where(e =>
                        (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, phrasePattern))
                        || (e.HierarchyPath != null && EF.Functions.ILike(e.HierarchyPath, phrasePattern))
                        || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, phrasePattern))
                        || EF.Functions.ILike(e.BodyText, phrasePattern)
                        || (
                            ((e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, first))
                             || (e.HierarchyPath != null && EF.Functions.ILike(e.HierarchyPath, first))
                             || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, first))
                             || EF.Functions.ILike(e.BodyText, first))
                            &&
                            ((e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, second))
                             || (e.HierarchyPath != null && EF.Functions.ILike(e.HierarchyPath, second))
                             || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, second))
                             || EF.Functions.ILike(e.BodyText, second))
                        ))
                    .ToListAsync(cancellationToken);

                candidates = broad.Where(e => MatchesSectionAllOrPhrase(e, normalizedQuery, tokens)).ToList();
            }
        }
        else
        {
            var rows = await query.ToListAsync(cancellationToken);
            candidates = rows.Where(e => MatchesSectionAllOrPhrase(e, normalizedQuery, tokens)).ToList();
        }

        var scored = candidates
            .Where(e => e.SectionId is not null)
            .Select(entry =>
            {
                var (score, matchSource) = ScoreSectionEntry(entry, normalizedQuery, tokens);
                return new { Entry = entry, Score = score, MatchSource = matchSource };
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.SearchOrder)
            .ToList();

        var totalSections = scored.Count;
        var pagedItems = scored
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(x =>
            {
                var (snippets, matchCount) = BuildSectionSnippets(x.Entry, normalizedQuery, tokens, maxSnippets: 3);
                return new TopicSectionSearchMatchDto(
                    DifficultyLevel: x.Entry.DifficultyLevel ?? (isUniversal ? "universal" : "beginner"),
                    SectionId: x.Entry.SectionId!,
                    SectionKind: x.Entry.SectionKind,
                    SectionTitle: x.Entry.SectionTitle ?? x.Entry.SectionId!,
                    LessonRevision: x.Entry.LessonRevision,
                    MatchSource: x.MatchSource,
                    Snippet: snippets.FirstOrDefault() ?? x.Entry.SectionTitle ?? string.Empty,
                    Snippets: snippets,
                    MatchCount: matchCount,
                    Score: x.Score,
                    HierarchyPath: x.Entry.HierarchyPath);
            })
            .ToList();

        return new TopicSearchResponse(
            TopicId: safeTopicId,
            Query: normalizedQuery,
            Difficulty: diffFilter,
            LessonRevision: activeLesson.Revision,
            Items: pagedItems,
            TotalSections: totalSections,
            Page: safePage,
            PageSize: safePageSize);
    }

    private static string? NormalizeDifficulty(string? difficulty)
    {
        if (string.IsNullOrWhiteSpace(difficulty)) return null;
        var norm = difficulty.Trim().ToLowerInvariant();
        return norm is "all" or "all-levels" ? null : norm;
    }

    private static bool MatchesSectionAllOrPhrase(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var sb = new StringBuilder();
        if (entry.HierarchyPath is not null) sb.Append(entry.HierarchyPath).Append(' ');
        if (entry.SectionTitle is not null) sb.Append(entry.SectionTitle).Append(' ');
        if (entry.ObjectivesText is not null) sb.Append(entry.ObjectivesText).Append(' ');
        sb.Append(entry.BodyText);
        var combined = sb.ToString();

        if (combined.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return tokens.All(t => combined.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesAllOrPhrase(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var combined = BuildCombinedText(entry);
        if (combined.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return tokens.All(t => combined.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static string BuildCombinedText(LessonSearchEntry entry)
    {
        var sb = new StringBuilder();
        sb.Append(entry.TopicTitle).Append(' ');
        if (entry.SectionTitle is not null) sb.Append(entry.SectionTitle).Append(' ');
        if (entry.TagsText is not null) sb.Append(entry.TagsText).Append(' ');
        if (entry.TopicDescription is not null) sb.Append(entry.TopicDescription).Append(' ');
        if (entry.CategoryName is not null) sb.Append(entry.CategoryName).Append(' ');
        if (entry.CollectionName is not null) sb.Append(entry.CollectionName).Append(' ');
        if (entry.ObjectivesText is not null) sb.Append(entry.ObjectivesText).Append(' ');
        sb.Append(entry.BodyText);
        return sb.ToString();
    }

    private static (int Score, string Source) ScoreTopicEntry(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var score = 0;
        var source = "content";

        // 1. Exact topic title match
        if (string.Equals(entry.TopicTitle, phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 1000;
            source = "title-exact";
        }
        // 2. Partial topic title match
        else if (entry.TopicTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 700;
            source = "title";
        }
        else if (tokens.All(t => entry.TopicTitle.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 650;
            source = "title";
        }

        // 3. Tag and description matches (prioritized above section titles)
        if (entry.TagsText is not null && entry.TagsText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 520;
            if (source == "content") source = "tag";
        }
        else if (entry.TagsText is not null && tokens.Any(t => entry.TagsText.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 440;
            if (source == "content") source = "tag";
        }

        if (entry.TopicDescription is not null && entry.TopicDescription.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 480;
            if (source == "content") source = "description";
        }

        // 4. Section title matches
        if (entry.SectionTitle is not null)
        {
            if (string.Equals(entry.SectionTitle, phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 360;
                if (source == "content") source = "section-title";
            }
            else if (entry.SectionTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 300;
                if (source == "content") source = "section-title";
            }
            else if (tokens.All(t => entry.SectionTitle.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                score += 260;
                if (source == "content") source = "section-title";
            }
        }

        // 5. Internal learning content matches
        if (entry.CategoryName is not null && entry.CategoryName.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 180;
        }

        if (entry.CollectionName is not null && entry.CollectionName.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 180;
        }

        if (entry.ObjectivesText is not null && entry.ObjectivesText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 160;
            if (source == "content") source = "objective";
        }

        if (entry.BodyText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 150;
        }
        else if (tokens.Any(t => entry.BodyText.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 100;
        }

        return (score, source);
    }

    private static (int Score, string Source) ScoreSectionEntry(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var score = 0;
        var source = "content";

        if (entry.SectionTitle is not null)
        {
            if (string.Equals(entry.SectionTitle, phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 1000;
                source = "section-title-exact";
            }
            else if (entry.SectionTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 700;
                source = "section-title";
            }
            else if (tokens.All(t => entry.SectionTitle.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                score += 650;
                source = "section-title";
            }
        }

        if (entry.HierarchyPath is not null)
        {
            if (entry.HierarchyPath.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 500;
                if (source == "content") source = "hierarchy-title";
            }
            else if (tokens.All(t => entry.HierarchyPath.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                score += 440;
                if (source == "content") source = "hierarchy-title";
            }
        }

        if (entry.ObjectivesText is not null)
        {
            if (entry.ObjectivesText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 420;
                if (source == "content") source = "objective";
            }
            else if (tokens.All(t => entry.ObjectivesText.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                score += 360;
                if (source == "content") source = "objective";
            }
        }

        if (entry.BodyText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 260;
        }
        else if (tokens.Any(t => entry.BodyText.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 160;
        }

        return (score, source);
    }

    private static (IReadOnlyList<string> Snippets, int MatchCount) BuildSectionSnippets(
        LessonSearchEntry entry,
        string phrase,
        string[] tokens,
        int maxSnippets)
    {
        var snippets = new List<string>();
        var totalMatches = 0;

        // Pick the primary text source that actually contains the query so snippets are always relevant.
        string candidate;
        if (!string.IsNullOrWhiteSpace(entry.BodyText) && ContainsPhraseOrToken(entry.BodyText, phrase, tokens))
        {
            candidate = entry.BodyText;
        }
        else if (!string.IsNullOrWhiteSpace(entry.ObjectivesText) && ContainsPhraseOrToken(entry.ObjectivesText, phrase, tokens))
        {
            candidate = entry.ObjectivesText;
        }
        else
        {
            candidate = !string.IsNullOrWhiteSpace(entry.BodyText)
                ? entry.BodyText
                : entry.ObjectivesText ?? entry.SectionTitle ?? entry.TopicTitle;
        }

        // Count matches in section title too if it matched there.
        if (!string.IsNullOrWhiteSpace(entry.SectionTitle) && entry.SectionTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            totalMatches += CountOccurrences(entry.SectionTitle, phrase);
        }

        // Locate non-overlapping snippet windows in candidate text.
        var usedRanges = new List<(int Start, int End)>();
        var matchTerm = candidate.Contains(phrase, StringComparison.OrdinalIgnoreCase)
            ? phrase
            : tokens.FirstOrDefault(t => candidate.Contains(t, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrEmpty(matchTerm))
        {
            var searchFrom = 0;
            while (searchFrom < candidate.Length)
            {
                var idx = candidate.IndexOf(matchTerm, searchFrom, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) break;

                totalMatches++;
                var start = Math.Max(0, idx - (SnippetLength / 3));
                var end = Math.Min(candidate.Length, start + SnippetLength);
                if (end - start < SnippetLength && start > 0)
                {
                    start = Math.Max(0, end - SnippetLength);
                }

                var overlaps = usedRanges.Any(r => start < r.End && end > r.Start);
                if (!overlaps && snippets.Count < maxSnippets)
                {
                    var slice = candidate[start..end].Trim();
                    var prefix = start > 0 ? "…" : string.Empty;
                    var suffix = end < candidate.Length ? "…" : string.Empty;
                    snippets.Add($"{prefix}{slice}{suffix}");
                    usedRanges.Add((start, end));
                }

                searchFrom = idx + matchTerm.Length;
            }
        }

        if (snippets.Count == 0 && !string.IsNullOrWhiteSpace(candidate))
        {
            var end = Math.Min(candidate.Length, SnippetLength);
            var slice = candidate[..end].Trim();
            snippets.Add(end < candidate.Length ? $"{slice}…" : slice);
        }

        return (snippets, Math.Max(1, totalMatches));
    }

    private static bool ContainsPhraseOrToken(string text, string phrase, string[] tokens) =>
        text.Contains(phrase, StringComparison.OrdinalIgnoreCase)
        || tokens.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));

    private static int CountOccurrences(string text, string term)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(term)) return 0;
        var count = 0;
        var idx = 0;
        while ((idx = text.IndexOf(term, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            idx += term.Length;
        }
        return count;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    [GeneratedRegex(@"```[\w+-]*|~~~", RegexOptions.Compiled)]
    private static partial Regex MarkdownFenceRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+", RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex MarkdownHeadingRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();
}

public sealed record GlobalTopicSearchItemDto(
    string TopicId,
    string TopicTitle,
    string? TopicDescription,
    string? CategoryId,
    string? CategoryName,
    string? CollectionId,
    string? CollectionName,
    IReadOnlyList<string> Tags,
    int LessonRevision,
    int BestScore,
    string TopMatchSource);

public sealed record GlobalTopicSearchResponse(
    string Query,
    IReadOnlyList<GlobalTopicSearchItemDto> Items,
    int TotalTopics,
    int Page,
    int PageSize);

public sealed record TopicSectionSearchMatchDto(
    string DifficultyLevel,
    string SectionId,
    string? SectionKind,
    string SectionTitle,
    int LessonRevision,
    string MatchSource,
    string Snippet,
    IReadOnlyList<string> Snippets,
    int MatchCount,
    int Score,
    string? HierarchyPath = null);

public sealed record TopicSearchResponse(
    string TopicId,
    string Query,
    string? Difficulty,
    int LessonRevision,
    IReadOnlyList<TopicSectionSearchMatchDto> Items,
    int TotalSections,
    int Page,
    int PageSize);
