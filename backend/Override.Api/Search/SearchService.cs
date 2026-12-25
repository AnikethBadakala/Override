using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;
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

        if (topic is null || !topic.IsActiveLibrary || topic.IsArchived)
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

            if (!levelEl.TryGetProperty("sections", out var sectionsEl) || sectionsEl.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var secEl in sectionsEl.EnumerateArray())
            {
                if (secEl.ValueKind != JsonValueKind.Object) continue;
                var secId = secEl.TryGetProperty("id", out var sidProp) ? sidProp.GetString()?.Trim() : null;
                var secKind = secEl.TryGetProperty("kind", out var skProp) ? skProp.GetString()?.Trim() : null;
                var secTitle = secEl.TryGetProperty("title", out var stProp) ? stProp.GetString()?.Trim() : null;
                if (string.IsNullOrEmpty(secId) || string.IsNullOrEmpty(secTitle)) continue;

                var bodySb = new StringBuilder();
                if (secEl.TryGetProperty("blocks", out var blocksEl) && blocksEl.ValueKind == JsonValueKind.Array)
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
                    SectionId = secId,
                    SectionKind = secKind,
                    SectionTitle = secTitle,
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

            case "mcq":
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

    public static async Task<GlobalSearchResponse> SearchAsync(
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
            return new GlobalSearchResponse(normalizedQuery, [], 0, 0, safePage, safePageSize);
        }

        var diffFilter = string.IsNullOrWhiteSpace(difficulty) ? null : difficulty.Trim().ToLowerInvariant();
        var catFilter = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId.Trim();

        List<LessonSearchEntry> candidates;

        if (dbContext.Database.IsNpgsql())
        {
            // PostgreSQL path: uses indexed FTS (simple dictionary preserves C#, .NET, HTTP/2, IAsyncEnumerable)
            // plus ILIKE trigram-backed matching for partial technical terms. Never scans lessons.DocumentJson.
            candidates = await QueryPostgresCandidatesAsync(dbContext, normalizedQuery, tokens, catFilter, diffFilter, cancellationToken);
        }
        else
        {
            // Non-Npgsql fallback (EF Core InMemory unit/integration tests)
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
            candidates = allRows
                .Where(e => MatchesAllOrPhrase(e, normalizedQuery, tokens))
                .ToList();
        }

        // Strict active-published safety filter: verify topic is not archived and has active published lesson.
        if (candidates.Count > 0)
        {
            var topicIds = candidates.Select(c => c.TopicId).Distinct(StringComparer.Ordinal).ToList();
            var allowedTopics = (await (
                from n in dbContext.CatalogNodes.AsNoTracking()
                join l in dbContext.Lessons.AsNoTracking() on n.Id equals l.TopicId
                where topicIds.Contains(n.Id)
                      && n.IsActiveLibrary
                      && !n.IsArchived
                      && l.Status == LessonStatuses.Published
                      && l.IsActivePublished
                select n.Id
            ).Distinct().ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);

            candidates = candidates.Where(c => allowedTopics.Contains(c.TopicId)).ToList();
        }

        // Score and rank strictly according to specification:
        // 1. Exact topic title match (1000)
        // 2. Partial topic title match (700)
        // 3. Section title match (500)
        // 4. Tag and description match (300)
        // 5. Relevant learning content match (100)
        var scored = candidates
            .Select(entry =>
            {
                var (score, matchSource) = ScoreEntry(entry, normalizedQuery, tokens);
                return new { Entry = entry, Score = score, MatchSource = matchSource };
            })
            .Where(x => x.Score > 0)
            .ToList();

        // Group matching entries under the same topic while preserving every exact section location.
        var groupedTopics = scored
            .GroupBy(x => x.Entry.TopicId, StringComparer.Ordinal)
            .Select(group =>
            {
                var topicEntry = group.FirstOrDefault(x => x.Entry.EntryType == SearchEntryTypes.Topic)?.Entry
                                 ?? group.First().Entry;
                var bestScore = group.Max(x => x.Score);

                var sectionMatches = group
                    .Where(x => x.Entry.EntryType == SearchEntryTypes.Section && x.Entry.SectionId is not null)
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.Entry.SearchOrder)
                    .Take(12)
                    .Select(x => new SearchSectionMatchDto(
                        DifficultyLevel: x.Entry.DifficultyLevel ?? "beginner",
                        SectionId: x.Entry.SectionId!,
                        SectionKind: x.Entry.SectionKind,
                        SectionTitle: x.Entry.SectionTitle ?? x.Entry.SectionId!,
                        LessonRevision: x.Entry.LessonRevision,
                        MatchSource: x.MatchSource,
                        Snippet: BuildSnippet(x.Entry, normalizedQuery, tokens),
                        Score: x.Score))
                    .ToList();

                // If only a topic-level match occurred (e.g. searching exact topic title),
                // include the topic snippet cleanly without inventing a section.
                var topicSnippet = BuildSnippet(topicEntry, normalizedQuery, tokens);
                var tags = string.IsNullOrWhiteSpace(topicEntry.TagsText)
                    ? []
                    : topicEntry.TagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                return new SearchTopicGroupDto(
                    TopicId: topicEntry.TopicId,
                    TopicTitle: topicEntry.TopicTitle,
                    CategoryId: topicEntry.CategoryId,
                    CategoryName: topicEntry.CategoryName,
                    CollectionId: topicEntry.CollectionId,
                    CollectionName: topicEntry.CollectionName,
                    Tags: tags,
                    LessonRevision: topicEntry.LessonRevision,
                    BestScore: bestScore,
                    TopMatchSource: group.OrderByDescending(x => x.Score).First().MatchSource,
                    Snippet: topicSnippet,
                    Matches: sectionMatches);
            })
            .OrderByDescending(g => g.BestScore)
            .ThenBy(g => g.TopicTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalSectionMatches = groupedTopics.Sum(g => Math.Max(1, g.Matches.Count));
        var pagedGroups = groupedTopics
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToList();

        return new GlobalSearchResponse(
            Query: normalizedQuery,
            Groups: pagedGroups,
            TotalTopics: groupedTopics.Count,
            TotalMatches: totalSectionMatches,
            Page: safePage,
            PageSize: safePageSize);
    }

    private static async Task<List<LessonSearchEntry>> QueryPostgresCandidatesAsync(
        OverrideDbContext dbContext,
        string normalizedQuery,
        string[] tokens,
        string? categoryId,
        string? difficulty,
        CancellationToken cancellationToken)
    {
        var query = dbContext.LessonSearchEntries.AsNoTracking();

        if (categoryId is not null)
        {
            query = query.Where(e => e.CategoryId == categoryId);
        }
        if (difficulty is not null)
        {
            query = query.Where(e => e.EntryType == SearchEntryTypes.Topic || e.DifficultyLevel == difficulty);
        }

        // PostgreSQL simple-dictionary FTS + ILIKE (accelerated by GIN pg_trgm indexes in migration SQL).
        // Using ILIKE per token ensures technical symbols like C#, .NET, OAuth 2.0, HTTP/2, IAsyncEnumerable
        // match accurately alongside partial substrings.
        var phrasePattern = $"%{EscapeLike(normalizedQuery)}%";
        var tokenPatterns = tokens.Select(t => $"%{EscapeLike(t)}%").ToArray();

        if (tokenPatterns.Length == 1)
        {
            var p = tokenPatterns[0];
            return await query
                .Where(e =>
                    EF.Functions.ILike(e.TopicTitle, p)
                    || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, p))
                    || (e.TagsText != null && EF.Functions.ILike(e.TagsText, p))
                    || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, p))
                    || (e.CategoryName != null && EF.Functions.ILike(e.CategoryName, p))
                    || (e.CollectionName != null && EF.Functions.ILike(e.CollectionName, p))
                    || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, p))
                    || EF.Functions.ILike(e.BodyText, p))
                .Take(300)
                .ToListAsync(cancellationToken);
        }

        // For multi-word queries, fetch phrase hits + all-token hits via server-side SQL filtering.
        // We narrow with the first two tokens + phrase to keep payloads tiny on free-tier PostgreSQL.
        var first = tokenPatterns[0];
        var second = tokenPatterns[1];

        var broad = await query
            .Where(e =>
                EF.Functions.ILike(e.TopicTitle, phrasePattern)
                || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, phrasePattern))
                || EF.Functions.ILike(e.BodyText, phrasePattern)
                || (
                    (EF.Functions.ILike(e.TopicTitle, first)
                     || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, first))
                     || (e.TagsText != null && EF.Functions.ILike(e.TagsText, first))
                     || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, first))
                     || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, first))
                     || EF.Functions.ILike(e.BodyText, first))
                    &&
                    (EF.Functions.ILike(e.TopicTitle, second)
                     || (e.SectionTitle != null && EF.Functions.ILike(e.SectionTitle, second))
                     || (e.TagsText != null && EF.Functions.ILike(e.TagsText, second))
                     || (e.TopicDescription != null && EF.Functions.ILike(e.TopicDescription, second))
                     || (e.ObjectivesText != null && EF.Functions.ILike(e.ObjectivesText, second))
                     || EF.Functions.ILike(e.BodyText, second))
                ))
            .Take(300)
            .ToListAsync(cancellationToken);

        return broad.Where(e => MatchesAllOrPhrase(e, normalizedQuery, tokens)).ToList();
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

    private static (int Score, string Source) ScoreEntry(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var score = 0;
        var source = "content";

        if (string.Equals(entry.TopicTitle, phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 1000;
            source = "title-exact";
        }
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

        if (entry.SectionTitle is not null)
        {
            if (string.Equals(entry.SectionTitle, phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 560;
                if (score < 700) source = "section-title";
            }
            else if (entry.SectionTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                score += 500;
                if (source == "content") source = "section-title";
            }
            else if (tokens.All(t => entry.SectionTitle.Contains(t, StringComparison.OrdinalIgnoreCase)))
            {
                score += 460;
                if (source == "content") source = "section-title";
            }
        }

        if (entry.TagsText is not null && entry.TagsText.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 320;
            if (source == "content") source = "tag";
        }
        else if (entry.TagsText is not null && tokens.Any(t => entry.TagsText.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 240;
            if (source == "content") source = "tag";
        }

        if (entry.TopicDescription is not null && entry.TopicDescription.Contains(phrase, StringComparison.OrdinalIgnoreCase))
        {
            score += 300;
            if (source == "content") source = "description";
        }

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

    private static string BuildSnippet(LessonSearchEntry entry, string phrase, string[] tokens)
    {
        var candidate = !string.IsNullOrWhiteSpace(entry.BodyText)
            ? entry.BodyText
            : entry.ObjectivesText ?? entry.TopicDescription ?? entry.TopicTitle;

        var idx = candidate.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            foreach (var token in tokens)
            {
                idx = candidate.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) break;
            }
        }

        if (idx < 0)
        {
            idx = 0;
        }

        var start = Math.Max(0, idx - (SnippetLength / 3));
        var end = Math.Min(candidate.Length, start + SnippetLength);
        if (end - start < SnippetLength && start > 0)
        {
            start = Math.Max(0, end - SnippetLength);
        }

        var slice = candidate[start..end].Trim();
        var prefix = start > 0 ? "…" : string.Empty;
        var suffix = end < candidate.Length ? "…" : string.Empty;
        return $"{prefix}{slice}{suffix}";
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

public sealed record SearchSectionMatchDto(
    string DifficultyLevel,
    string SectionId,
    string? SectionKind,
    string SectionTitle,
    int LessonRevision,
    string MatchSource,
    string Snippet,
    int Score);

public sealed record SearchTopicGroupDto(
    string TopicId,
    string TopicTitle,
    string? CategoryId,
    string? CategoryName,
    string? CollectionId,
    string? CollectionName,
    IReadOnlyList<string> Tags,
    int LessonRevision,
    int BestScore,
    string TopMatchSource,
    string Snippet,
    IReadOnlyList<SearchSectionMatchDto> Matches);

public sealed record GlobalSearchResponse(
    string Query,
    IReadOnlyList<SearchTopicGroupDto> Groups,
    int TotalTopics,
    int TotalMatches,
    int Page,
    int PageSize);
