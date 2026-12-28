using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Learning;
using Override.Api.Lessons;

namespace Override.Api.Library;

public static class KnowledgeLibraryEndpoints
{
    public static IEndpointRouteBuilder MapKnowledgeLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // Learner-Facing Active Knowledge Library Endpoints
        // =========================================================

        app.MapGet("/api/library/overview", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var activeCategories = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track && n.IsActiveLibrary && !n.IsArchived)
                .OrderBy(n => n.DisplayOrder)
                .ThenBy(n => n.Name)
                .Select(n => new { n.Id, n.Name, n.Description, n.DisplayOrder })
                .ToListAsync(cancellationToken);

            var activeCollections = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module && n.IsActiveLibrary && !n.IsArchived)
                .OrderBy(n => n.DisplayOrder)
                .ThenBy(n => n.Name)
                .Select(n => new { n.Id, n.ParentId, n.Name, n.Description, n.DisplayOrder })
                .ToListAsync(cancellationToken);

            var publishedTopicIds = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => l.TopicId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var publishedSet = publishedTopicIds.ToHashSet(StringComparer.Ordinal);

            var activeTopics = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic
                            && n.IsActiveLibrary
                            && !n.IsArchived
                            && publishedTopicIds.Contains(n.Id))
                .Select(n => new { n.Id, n.ParentId, n.CategoryId, n.TagsJson })
                .ToListAsync(cancellationToken);

            var allTags = activeTopics
                .SelectMany(t => KnowledgeLibraryService.ParseTags(t.TagsJson))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var colById = activeCollections.ToDictionary(c => c.Id, StringComparer.Ordinal);

            var categoryDtos = activeCategories.Select(cat =>
            {
                var catCols = activeCollections
                    .Where(c => string.Equals(c.ParentId, cat.Id, StringComparison.Ordinal))
                    .Select(c => new LibraryCollectionSummaryDto(
                        c.Id,
                        cat.Id,
                        c.Name,
                        c.Description,
                        c.DisplayOrder,
                        activeTopics.Count(t => string.Equals(t.ParentId, c.Id, StringComparison.Ordinal))))
                    .ToList();

                var catTopicCount = activeTopics.Count(t =>
                    string.Equals(t.CategoryId, cat.Id, StringComparison.Ordinal)
                    || string.Equals(t.ParentId, cat.Id, StringComparison.Ordinal)
                    || (t.ParentId is not null && colById.TryGetValue(t.ParentId, out var pc) && string.Equals(pc.ParentId, cat.Id, StringComparison.Ordinal)));

                return new LibraryCategorySummaryDto(
                    cat.Id,
                    cat.Name,
                    cat.Description,
                    cat.DisplayOrder,
                    catCols.Count,
                    catTopicCount,
                    catCols);
            }).ToList();

            return Results.Ok(new LibraryOverviewDto(
                ActiveCategories: categoryDtos.Count,
                ActiveCollections: activeCollections.Count,
                ActivePublishedTopics: activeTopics.Count(t => publishedSet.Contains(t.Id)),
                Categories: categoryDtos,
                AvailableTags: allTags));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetLibraryOverview");

        app.MapGet("/api/library/topics", async (
            string? q,
            string? categoryId,
            string? collectionId,
            string? tag,
            string? sort,
            int? page,
            int? pageSize,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 24, 1, 100);
            var term = (q ?? string.Empty).Trim().ToLowerInvariant();
            var tagTerm = (tag ?? string.Empty).Trim();

            var publishedLessons = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.TopicId, l.Revision, l.SchemaVersion, l.PublishedAtUtc, l.UpdatedAtUtc, l.DocumentJson })
                .ToListAsync(cancellationToken);

            var lessonMap = publishedLessons.ToDictionary(l => l.TopicId, StringComparer.Ordinal);
            var publishedIds = lessonMap.Keys.ToList();

            if (publishedIds.Count == 0)
            {
                return Results.Ok(new PagedResponse<LibraryTopicCardDto>([], 0, safePage, safePageSize));
            }

            var allCategories = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track)
                .Select(n => new { n.Id, n.Name })
                .ToDictionaryAsync(n => n.Id, n => n.Name, StringComparer.Ordinal, cancellationToken);

            var allCollections = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module)
                .Select(n => new { n.Id, n.ParentId, n.Name })
                .ToDictionaryAsync(n => n.Id, StringComparer.Ordinal, cancellationToken);

            var topics = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic
                            && n.IsActiveLibrary
                            && !n.IsArchived
                            && publishedIds.Contains(n.Id))
                .ToListAsync(cancellationToken);

            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);

            var userProgressRows = await dbContext.UserTopicProgress
                .AsNoTracking()
                .Where(p => p.UserId == userId.Value && publishedIds.Contains(p.TopicId))
                .GroupBy(p => p.TopicId)
                .Select(g => new
                {
                    TopicId = g.Key,
                    AnyCompleted = g.Any(x => x.Status == TopicProgressStatuses.Completed),
                    AnyInProgress = g.Any(x => x.Status == TopicProgressStatuses.InProgress)
                })
                .ToDictionaryAsync(x => x.TopicId, StringComparer.Ordinal, cancellationToken);

            var sectionProgressRows = await dbContext.UserSectionProgress
                .AsNoTracking()
                .Where(s => s.UserId == userId.Value && publishedIds.Contains(s.TopicId) && s.IsCompleted)
                .Select(s => new { s.TopicId, s.DifficultyLevel, s.LessonRevision, s.SectionId })
                .ToListAsync(cancellationToken);

            var bookmarkSet = (await dbContext.Bookmarks
                .AsNoTracking()
                .Where(b => b.UserId == userId.Value && publishedIds.Contains(b.TopicId))
                .Select(b => b.TopicId)
                .ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);

            var projected = topics.Select(t =>
            {
                var lesson = lessonMap[t.Id];
                var isUniversal = LearningService.IsUniversalSchema(lesson.SchemaVersion);
                var col = t.ParentId is not null && allCollections.TryGetValue(t.ParentId, out var cObj) ? cObj : null;
                var resolvedCatId = !string.IsNullOrEmpty(t.CategoryId)
                    ? t.CategoryId
                    : col?.ParentId ?? (t.ParentId is not null && allCategories.ContainsKey(t.ParentId) ? t.ParentId : string.Empty);
                var catName = !string.IsNullOrEmpty(resolvedCatId) && allCategories.TryGetValue(resolvedCatId, out var cn)
                    ? cn
                    : t.LearningTrack;
                var colName = col?.Name ?? t.ModuleName;
                var tags = KnowledgeLibraryService.ParseTags(t.TagsJson);
                var isMastered = masteredSet.Contains(t.Id);

                var matchingSecIds = sectionProgressRows
                    .Where(s => string.Equals(s.TopicId, t.Id, StringComparison.Ordinal)
                                && (isUniversal
                                    ? s.DifficultyLevel == string.Empty
                                    : s.LessonRevision == lesson.Revision))
                    .Select(s => s.SectionId);
                var (completedSecs, totalSecs, progressPct) = LearningService.ComputeSectionProgress(
                    lesson.DocumentJson,
                    isUniversal,
                    string.Empty,
                    matchingSecIds);

                var progStatus = isMastered || (isUniversal && totalSecs > 0 && completedSecs >= totalSecs)
                    ? TopicProgressStatuses.Completed
                    : (completedSecs > 0 || (userProgressRows.TryGetValue(t.Id, out var pr) && (pr.AnyCompleted || pr.AnyInProgress)))
                        ? TopicProgressStatuses.InProgress
                        : TopicProgressStatuses.NotStarted;

                return new LibraryTopicCardDto(
                    Id: t.Id,
                    Title: t.Name,
                    Description: t.Description ?? t.LearningObjectives,
                    CategoryId: string.IsNullOrEmpty(resolvedCatId) ? null : resolvedCatId,
                    CategoryName: catName,
                    CollectionId: col?.Id,
                    CollectionName: colName,
                    Tags: tags,
                    DisplayOrder: t.DisplayOrder,
                    AvailableLevels: isUniversal ? [] : LessonService.ExtractLevels(lesson.DocumentJson),
                    EstimatedMinutes: LessonService.ExtractEstimatedMinutes(lesson.DocumentJson),
                    PublishedRevision: lesson.Revision,
                    ProgressStatus: progStatus,
                    IsMastered: isMastered,
                    IsBookmarked: bookmarkSet.Contains(t.Id),
                    CreatedAtUtc: t.CreatedAtUtc,
                    UpdatedAtUtc: lesson.PublishedAtUtc ?? t.UpdatedAtUtc,
                    TopicScope: t.TopicScope,
                    CompletedSections: completedSecs,
                    TotalSections: totalSecs,
                    ProgressPercent: progressPct,
                    IsUniversal: isUniversal);
            });

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                projected = projected.Where(t => string.Equals(t.CategoryId, cid, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(collectionId))
            {
                if (string.Equals(collectionId, "__none__", StringComparison.Ordinal))
                {
                    projected = projected.Where(t => t.CollectionId is null);
                }
                else
                {
                    var colId = collectionId.Trim();
                    projected = projected.Where(t => string.Equals(t.CollectionId, colId, StringComparison.Ordinal));
                }
            }

            if (tagTerm.Length > 0)
            {
                projected = projected.Where(t => t.Tags.Any(x => string.Equals(x, tagTerm, StringComparison.OrdinalIgnoreCase)));
            }

            if (term.Length > 0)
            {
                projected = projected.Where(t =>
                    t.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (t.Description is not null && t.Description.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (t.CategoryName is not null && t.CategoryName.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (t.CollectionName is not null && t.CollectionName.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || t.Tags.Any(x => x.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            var ordered = (sort?.Trim().ToLowerInvariant()) switch
            {
                "recent" => projected.OrderByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
                "updated" => projected.OrderByDescending(t => t.UpdatedAtUtc).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
                _ => projected.OrderBy(t => t.DisplayOrder).ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            };

            var list = ordered.ToList();
            var items = list.Skip((safePage - 1) * safePageSize).Take(safePageSize).ToList();
            return Results.Ok(new PagedResponse<LibraryTopicCardDto>(items, list.Count, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListLibraryTopics");

        // =========================================================
        // Admin Category Management
        // =========================================================

        app.MapGet("/api/admin/categories", async (
            bool? includeArchived,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var query = dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track && n.IsActiveLibrary);

            if (includeArchived != true)
            {
                query = query.Where(n => !n.IsArchived);
            }

            var categories = await query
                .OrderBy(n => n.DisplayOrder)
                .ThenBy(n => n.Name)
                .ToListAsync(cancellationToken);

            var colCounts = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module && n.IsActiveLibrary && n.ParentId != null)
                .GroupBy(n => n.ParentId!)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CategoryId, x => x.Count, StringComparer.Ordinal, cancellationToken);

            var topicCounts = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.IsActiveLibrary && n.CategoryId != null)
                .GroupBy(n => n.CategoryId!)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CategoryId, x => x.Count, StringComparer.Ordinal, cancellationToken);

            var result = categories.Select(c => new AdminCategoryDto(
                c.Id,
                c.Name,
                c.Description,
                c.DisplayOrder,
                c.IsArchived,
                c.IsLegacy,
                colCounts.GetValueOrDefault(c.Id),
                topicCounts.GetValueOrDefault(c.Id),
                c.CreatedAtUtc,
                c.UpdatedAtUtc)).ToList();

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListCategories");

        app.MapPost("/api/admin/categories", async (
            SaveCategoryRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Category name is required."]
                });
            }

            var maxOrder = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track && n.IsActiveLibrary)
                .Select(n => (int?)n.DisplayOrder)
                .MaxAsync(cancellationToken) ?? 0;

            var now = DateTimeOffset.UtcNow;
            var category = new CatalogNode
            {
                Id = KnowledgeLibraryService.GenerateCategoryId(),
                NodeType = CatalogNodeTypes.Track,
                Name = name.Length > 500 ? name[..500] : name,
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                Sequence = $"CAT-{maxOrder + 1:D3}",
                DisplayOrder = request.DisplayOrder ?? (maxOrder + 1),
                IsLearnable = false,
                IsActiveLibrary = true,
                IsArchived = false,
                IsLegacy = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.CatalogNodes.Add(category);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/admin/categories/{category.Id}", new AdminCategoryDto(
                category.Id, category.Name, category.Description, category.DisplayOrder,
                category.IsArchived, category.IsLegacy, 0, 0, category.CreatedAtUtc, category.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCreateCategory");

        app.MapPut("/api/admin/categories/{id}", async (
            string id,
            SaveCategoryRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var category = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null) return Results.NotFound();

            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Category name is required."]
                });
            }

            var oldName = category.Name;
            category.Name = name.Length > 500 ? name[..500] : name;
            category.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            if (request.DisplayOrder.HasValue)
            {
                category.DisplayOrder = request.DisplayOrder.Value;
            }
            category.IsActiveLibrary = true;
            category.UpdatedAtUtc = DateTimeOffset.UtcNow;

            if (!string.Equals(oldName, category.Name, StringComparison.Ordinal))
            {
                var childNodes = await dbContext.CatalogNodes
                    .Where(n => n.CategoryId == category.Id || n.ParentId == category.Id)
                    .ToListAsync(cancellationToken);
                foreach (var child in childNodes)
                {
                    child.LearningTrack = category.Name;
                    child.UpdatedAtUtc = category.UpdatedAtUtc;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            var colCount = await dbContext.CatalogNodes.AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Module && n.ParentId == category.Id && n.IsActiveLibrary, cancellationToken);
            var topicCount = await dbContext.CatalogNodes.AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Topic && n.CategoryId == category.Id && n.IsActiveLibrary, cancellationToken);

            return Results.Ok(new AdminCategoryDto(
                category.Id, category.Name, category.Description, category.DisplayOrder,
                category.IsArchived, category.IsLegacy, colCount, topicCount, category.CreatedAtUtc, category.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUpdateCategory");

        app.MapPost("/api/admin/categories/reorder", async (
            ReorderNodesRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (request.OrderedIds is null || request.OrderedIds.Count == 0)
            {
                return Results.NoContent();
            }

            var nodes = await dbContext.CatalogNodes
                .Where(n => n.NodeType == CatalogNodeTypes.Track && request.OrderedIds.Contains(n.Id))
                .ToListAsync(cancellationToken);
            var map = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var now = DateTimeOffset.UtcNow;
            var order = 1;
            foreach (var id in request.OrderedIds)
            {
                if (map.TryGetValue(id, out var node))
                {
                    node.DisplayOrder = order++;
                    node.UpdatedAtUtc = now;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminReorderCategories");

        app.MapPatch("/api/admin/categories/{id}/archive", async (
            string id,
            ArchiveToggleRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var category = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null) return Results.NotFound();

            if (request.IsArchived && request.Confirm != true)
            {
                var associatedTopics = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .CountAsync(n => n.NodeType == CatalogNodeTypes.Topic
                                     && !n.IsArchived
                                     && (n.CategoryId == category.Id || n.ParentId == category.Id),
                        cancellationToken);
                if (associatedTopics > 0)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: $"This category has {associatedTopics} associated topic(s). Explicit confirmation is required to archive it.");
                }
            }

            category.IsArchived = request.IsArchived;
            category.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);

            var catTopicIds = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && (n.CategoryId == category.Id || n.ParentId == category.Id))
                .Select(n => n.Id)
                .ToListAsync(cancellationToken);
            foreach (var tid in catTopicIds)
            {
                await Override.Api.Search.SearchService.SyncTopicAsync(dbContext, tid, cancellationToken, saveChanges: false);
            }
            if (catTopicIds.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new { category.Id, category.IsArchived });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminArchiveCategory");

        // =========================================================
        // Admin Collection Management
        // =========================================================

        app.MapGet("/api/admin/collections", async (
            string? categoryId,
            bool? includeArchived,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var query = dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module && n.IsActiveLibrary);

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                query = query.Where(n => n.ParentId == cid);
            }

            if (includeArchived != true)
            {
                query = query.Where(n => !n.IsArchived);
            }

            var cols = await query
                .OrderBy(n => n.DisplayOrder)
                .ThenBy(n => n.Name)
                .ToListAsync(cancellationToken);

            var categoryNames = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track)
                .Select(n => new { n.Id, n.Name })
                .ToDictionaryAsync(n => n.Id, n => n.Name, StringComparer.Ordinal, cancellationToken);

            var topicCounts = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.IsActiveLibrary && n.ParentId != null)
                .GroupBy(n => n.ParentId!)
                .Select(g => new { CollectionId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CollectionId, x => x.Count, StringComparer.Ordinal, cancellationToken);

            var result = cols.Select(c => new AdminCollectionDto(
                c.Id,
                c.ParentId ?? string.Empty,
                c.ParentId is not null ? categoryNames.GetValueOrDefault(c.ParentId) : c.LearningTrack,
                c.Name,
                c.Description,
                c.DisplayOrder,
                c.IsArchived,
                c.IsLegacy,
                topicCounts.GetValueOrDefault(c.Id),
                c.CreatedAtUtc,
                c.UpdatedAtUtc)).ToList();

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListCollections");

        app.MapPost("/api/admin/collections", async (
            SaveCollectionRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Collection name is required."]
                });
            }

            var category = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == request.CategoryId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["categoryId"] = ["Valid target category is required."]
                });
            }

            var maxOrder = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module && n.ParentId == category.Id)
                .Select(n => (int?)n.DisplayOrder)
                .MaxAsync(cancellationToken) ?? 0;

            var now = DateTimeOffset.UtcNow;
            var collection = new CatalogNode
            {
                Id = KnowledgeLibraryService.GenerateCollectionId(),
                ParentId = category.Id,
                CategoryId = category.Id,
                NodeType = CatalogNodeTypes.Module,
                Name = name.Length > 500 ? name[..500] : name,
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                LearningTrack = category.Name,
                Sequence = $"COL-{maxOrder + 1:D3}",
                DisplayOrder = request.DisplayOrder ?? (maxOrder + 1),
                IsLearnable = false,
                IsActiveLibrary = true,
                IsArchived = false,
                IsLegacy = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.CatalogNodes.Add(collection);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/admin/collections/{collection.Id}", new AdminCollectionDto(
                collection.Id, category.Id, category.Name, collection.Name, collection.Description,
                collection.DisplayOrder, collection.IsArchived, collection.IsLegacy, 0,
                collection.CreatedAtUtc, collection.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCreateCollection");

        app.MapPut("/api/admin/collections/{id}", async (
            string id,
            SaveCollectionRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var collection = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Module, cancellationToken);
            if (collection is null) return Results.NotFound();

            var name = request.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["name"] = ["Collection name is required."]
                });
            }

            var category = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == request.CategoryId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["categoryId"] = ["Valid target category is required."]
                });
            }

            var now = DateTimeOffset.UtcNow;
            collection.Name = name.Length > 500 ? name[..500] : name;
            collection.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            collection.ParentId = category.Id;
            collection.CategoryId = category.Id;
            collection.LearningTrack = category.Name;
            if (request.DisplayOrder.HasValue)
            {
                collection.DisplayOrder = request.DisplayOrder.Value;
            }
            collection.IsActiveLibrary = true;
            collection.UpdatedAtUtc = now;

            // Keep child topics synchronized with moved/renamed collection
            var childTopics = await dbContext.CatalogNodes
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId == collection.Id)
                .ToListAsync(cancellationToken);
            foreach (var child in childTopics)
            {
                child.CategoryId = category.Id;
                child.LearningTrack = category.Name;
                child.ModuleName = collection.Name;
                child.UpdatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Ok(new AdminCollectionDto(
                collection.Id, category.Id, category.Name, collection.Name, collection.Description,
                collection.DisplayOrder, collection.IsArchived, collection.IsLegacy, childTopics.Count,
                collection.CreatedAtUtc, collection.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUpdateCollection");

        app.MapPost("/api/admin/collections/reorder", async (
            ReorderNodesRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (request.OrderedIds is null || request.OrderedIds.Count == 0)
            {
                return Results.NoContent();
            }

            var nodes = await dbContext.CatalogNodes
                .Where(n => n.NodeType == CatalogNodeTypes.Module && request.OrderedIds.Contains(n.Id))
                .ToListAsync(cancellationToken);
            var map = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var now = DateTimeOffset.UtcNow;
            var order = 1;
            foreach (var id in request.OrderedIds)
            {
                if (map.TryGetValue(id, out var node))
                {
                    node.DisplayOrder = order++;
                    node.UpdatedAtUtc = now;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminReorderCollections");

        app.MapPatch("/api/admin/collections/{id}/archive", async (
            string id,
            ArchiveToggleRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var collection = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Module, cancellationToken);
            if (collection is null) return Results.NotFound();

            if (request.IsArchived && request.Confirm != true)
            {
                var topicCount = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .CountAsync(n => n.NodeType == CatalogNodeTypes.Topic
                                     && !n.IsArchived
                                     && n.ParentId == collection.Id,
                        cancellationToken);
                if (topicCount > 0)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status409Conflict,
                        title: $"This collection contains {topicCount} topic(s). Explicit confirmation is required to archive it.");
                }
            }

            collection.IsArchived = request.IsArchived;
            collection.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);

            var colTopicIds = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId == collection.Id)
                .Select(n => n.Id)
                .ToListAsync(cancellationToken);
            foreach (var tid in colTopicIds)
            {
                await Override.Api.Search.SearchService.SyncTopicAsync(dbContext, tid, cancellationToken, saveChanges: false);
            }
            if (colTopicIds.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new { collection.Id, collection.IsArchived });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminArchiveCollection");

        // =========================================================
        // Admin Independent Library Statistics (No Legacy Counts)
        // =========================================================

        app.MapGet("/api/admin/library-stats", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var topics = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && (n.IsActiveLibrary || n.IsArchived || n.IsContentDeleted))
                .Select(n => new { n.Id, n.IsArchived, n.IsContentDeleted, n.IsActiveLibrary })
                .ToListAsync(cancellationToken);

            var publishedTopicIds = (await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => l.TopicId)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

            var deletedCount = topics.Count(t => t.IsContentDeleted);
            var archivedCount = topics.Count(t => !t.IsContentDeleted && t.IsArchived);
            var publishedCount = topics.Count(t => !t.IsContentDeleted && !t.IsArchived && t.IsActiveLibrary && publishedTopicIds.Contains(t.Id));
            var draftCount = topics.Count(t => !t.IsContentDeleted && !t.IsArchived && t.IsActiveLibrary && !publishedTopicIds.Contains(t.Id));

            var availableCategories = await dbContext.CatalogNodes
                .AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Track && n.IsActiveLibrary && !n.IsArchived, cancellationToken);

            var availableCollections = await dbContext.CatalogNodes
                .AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Module && n.IsActiveLibrary && !n.IsArchived, cancellationToken);

            return Results.Ok(new AdminLibraryStatsDto(
                PublishedTopics: publishedCount,
                DraftTopics: draftCount,
                ArchivedTopics: archivedCount,
                DeletedTopics: deletedCount,
                AvailableCategories: availableCategories,
                AvailableCollections: availableCollections));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetLibraryStats");

        // =========================================================
        // Admin Independent Topic Management
        // =========================================================

        app.MapGet("/api/admin/topics", async (
            string? search,
            string? categoryId,
            string? collectionId,
            string? status,
            bool? includeArchived,
            bool? includeDeleted,
            int? page,
            int? pageSize,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 50, 1, 200);
            var term = (search ?? string.Empty).Trim().ToLowerInvariant();
            var statusFilter = (status ?? string.Empty).Trim();

            var query = dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && (n.IsActiveLibrary || n.IsContentDeleted));

            if (string.Equals(statusFilter, "Deleted", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(n => n.IsContentDeleted);
            }
            else if (includeDeleted != true)
            {
                query = query.Where(n => !n.IsContentDeleted);
            }

            if (string.Equals(statusFilter, "Archived", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(n => n.IsArchived && !n.IsContentDeleted);
            }
            else if (includeArchived != true && string.IsNullOrEmpty(statusFilter))
            {
                query = query.Where(n => !n.IsArchived);
            }

            if (string.Equals(statusFilter, "Published", StringComparison.OrdinalIgnoreCase))
            {
                var pubIds = dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                    .Select(l => l.TopicId);
                query = query.Where(n => !n.IsArchived && !n.IsContentDeleted && pubIds.Contains(n.Id));
            }
            else if (string.Equals(statusFilter, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                var pubIds = dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                    .Select(l => l.TopicId);
                query = query.Where(n => !n.IsArchived && !n.IsContentDeleted && !pubIds.Contains(n.Id));
            }

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                query = query.Where(n => n.CategoryId == cid || n.ParentId == cid);
            }

            if (!string.IsNullOrWhiteSpace(collectionId))
            {
                var colId = collectionId.Trim();
                query = query.Where(n => n.ParentId == colId);
            }

            if (term.Length > 0)
            {
                query = query.Where(n =>
                    n.Name.ToLower().Contains(term)
                    || (n.Description != null && n.Description.ToLower().Contains(term))
                    || (n.LearningTrack != null && n.LearningTrack.ToLower().Contains(term))
                    || (n.ModuleName != null && n.ModuleName.ToLower().Contains(term)));
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var topics = await query
                .OrderBy(n => n.DisplayOrder)
                .ThenByDescending(n => n.UpdatedAtUtc)
                .Skip((safePage - 1) * safePageSize)
                .Take(safePageSize)
                .ToListAsync(cancellationToken);

            var topicIds = topics.Select(t => t.Id).ToList();

            var lessonStats = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => topicIds.Contains(l.TopicId))
                .GroupBy(l => l.TopicId)
                .Select(g => new
                {
                    TopicId = g.Key,
                    ActivePublishedLessonId = g
                        .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                        .Select(l => (Guid?)l.Id)
                        .FirstOrDefault(),
                    ActivePublishedRevision = g
                        .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                        .Select(l => (int?)l.Revision)
                        .FirstOrDefault(),
                    LatestDraftLessonId = g
                        .Where(l => l.Status == LessonStatuses.Draft)
                        .OrderByDescending(l => l.Revision)
                        .Select(l => (Guid?)l.Id)
                        .FirstOrDefault(),
                    LatestDraftRevision = g
                        .Where(l => l.Status == LessonStatuses.Draft)
                        .OrderByDescending(l => l.Revision)
                        .Select(l => (int?)l.Revision)
                        .FirstOrDefault(),
                    DraftCount = g.Count(l => l.Status == LessonStatuses.Draft),
                    TotalRevisions = g.Count()
                })
                .ToDictionaryAsync(x => x.TopicId, StringComparer.Ordinal, cancellationToken);

            var categoryNames = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Track)
                .Select(n => new { n.Id, n.Name })
                .ToDictionaryAsync(n => n.Id, n => n.Name, StringComparer.Ordinal, cancellationToken);

            var collectionMap = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Module)
                .Select(n => new { n.Id, n.ParentId, n.Name })
                .ToDictionaryAsync(n => n.Id, StringComparer.Ordinal, cancellationToken);

            var items = topics.Select(t =>
            {
                lessonStats.TryGetValue(t.Id, out var st);
                var col = t.ParentId is not null && collectionMap.TryGetValue(t.ParentId, out var cObj) ? cObj : null;
                var resolvedCatId = !string.IsNullOrEmpty(t.CategoryId)
                    ? t.CategoryId
                    : col?.ParentId ?? (t.ParentId is not null && categoryNames.ContainsKey(t.ParentId) ? t.ParentId : null);
                var catName = resolvedCatId is not null && categoryNames.TryGetValue(resolvedCatId, out var cn) ? cn : t.LearningTrack;
                var contentStatus = t.IsContentDeleted
                    ? "Deleted"
                    : t.IsArchived
                        ? "Archived"
                        : st?.ActivePublishedRevision is not null
                            ? "Published"
                            : "Draft";

                return new AdminTopicDto(
                    Id: t.Id,
                    Title: t.Name,
                    Description: t.Description ?? t.LearningObjectives,
                    CategoryId: resolvedCatId,
                    CategoryName: catName,
                    CollectionId: col?.Id,
                    CollectionName: col?.Name ?? t.ModuleName,
                    Tags: KnowledgeLibraryService.ParseTags(t.TagsJson),
                    DisplayOrder: t.DisplayOrder,
                    IsArchived: t.IsArchived,
                    IsLegacy: t.IsLegacy,
                    Availability: contentStatus == "Published" ? "Available" : contentStatus,
                    ActivePublishedRevision: st?.ActivePublishedRevision,
                    DraftCount: st?.DraftCount ?? 0,
                    TotalRevisions: st?.TotalRevisions ?? 0,
                    CreatedAtUtc: t.CreatedAtUtc,
                    UpdatedAtUtc: t.UpdatedAtUtc,
                    ContentStatus: contentStatus,
                    IsContentDeleted: t.IsContentDeleted,
                    ActivePublishedLessonId: st?.ActivePublishedLessonId,
                    LatestDraftRevision: st?.LatestDraftRevision,
                    LatestDraftLessonId: st?.LatestDraftLessonId,
                    TopicScope: t.TopicScope);
            }).ToList();

            return Results.Ok(new PagedResponse<AdminTopicDto>(items, totalCount, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListTopics");

        app.MapPost("/api/admin/topics", async (
            SaveTopicRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var title = request.Title?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["title"] = ["Topic title is required."]
                });
            }

            var category = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == request.CategoryId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["categoryId"] = ["Valid category is required."]
                });
            }

            CatalogNode? collection = null;
            if (!string.IsNullOrWhiteSpace(request.CollectionId))
            {
                collection = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == request.CollectionId && n.NodeType == CatalogNodeTypes.Module, cancellationToken);
                if (collection is null)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["collectionId"] = ["Selected collection was not found."]
                    });
                }
                if (!string.Equals(collection.ParentId, category.Id, StringComparison.Ordinal))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["collectionId"] = [$"Collection '{collection.Name}' does not belong to category '{category.Name}'."]
                    });
                }
            }

            var parentId = collection?.Id ?? category.Id;
            var maxOrder = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && n.ParentId == parentId)
                .Select(n => (int?)n.DisplayOrder)
                .MaxAsync(cancellationToken) ?? 0;

            var dupExists = await dbContext.CatalogNodes
                .AsNoTracking()
                .AnyAsync(n => n.NodeType == CatalogNodeTypes.Topic
                               && n.IsActiveLibrary
                               && !n.IsArchived
                               && n.Name.ToLower() == title.ToLowerInvariant(),
                    cancellationToken);

            var now = DateTimeOffset.UtcNow;
            var topic = new CatalogNode
            {
                Id = KnowledgeLibraryService.GenerateTopicId(),
                ParentId = parentId,
                CategoryId = category.Id,
                NodeType = CatalogNodeTypes.Topic,
                Name = title.Length > 500 ? title[..500] : title,
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                LearningTrack = category.Name,
                ModuleName = collection?.Name,
                Sequence = $"IND-{maxOrder + 1:D3}",
                DisplayOrder = request.DisplayOrder ?? (maxOrder + 1),
                TagsJson = KnowledgeLibraryService.SerializeTags(request.Tags),
                TopicScope = LessonHierarchy.NormalizeTopicScope(request.TopicScope),
                IsLearnable = true,
                IsActiveLibrary = true,
                IsArchived = false,
                IsLegacy = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            dbContext.CatalogNodes.Add(topic);
            await dbContext.SaveChangesAsync(cancellationToken);

            var dto = new AdminTopicDto(
                topic.Id, topic.Name, topic.Description, category.Id, category.Name,
                collection?.Id, collection?.Name, KnowledgeLibraryService.ParseTags(topic.TagsJson),
                topic.DisplayOrder, topic.IsArchived, topic.IsLegacy, "Draft Only",
                null, 0, 0, topic.CreatedAtUtc, topic.UpdatedAtUtc);

            return Results.Created($"/api/admin/topics/{topic.Id}", new
            {
                topic = dto,
                duplicateWarning = dupExists
                    ? $"Another active topic titled '{title}' already exists. Independent topics with similar titles are allowed."
                    : null
            });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminCreateTopic");

        app.MapPut("/api/admin/topics/{id}", async (
            string id,
            SaveTopicRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var topic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            var title = request.Title?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["title"] = ["Topic title is required."]
                });
            }

            var category = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == request.CategoryId && n.NodeType == CatalogNodeTypes.Track, cancellationToken);
            if (category is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["categoryId"] = ["Valid category is required."]
                });
            }

            CatalogNode? collection = null;
            if (!string.IsNullOrWhiteSpace(request.CollectionId))
            {
                collection = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == request.CollectionId && n.NodeType == CatalogNodeTypes.Module, cancellationToken);
                if (collection is null || !string.Equals(collection.ParentId, category.Id, StringComparison.Ordinal))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["collectionId"] = ["Selected collection does not belong to the chosen category."]
                    });
                }
            }

            topic.Name = title.Length > 500 ? title[..500] : title;
            topic.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            topic.ParentId = collection?.Id ?? category.Id;
            topic.CategoryId = category.Id;
            topic.LearningTrack = category.Name;
            topic.ModuleName = collection?.Name;
            topic.TagsJson = KnowledgeLibraryService.SerializeTags(request.Tags);
            if (request.TopicScope is not null)
            {
                var trimmedScope = request.TopicScope.Trim();
                topic.TopicScope = trimmedScope.Length == 0 ? null : LessonHierarchy.NormalizeTopicScope(trimmedScope);
            }
            if (request.DisplayOrder.HasValue)
            {
                topic.DisplayOrder = request.DisplayOrder.Value;
            }
            topic.IsActiveLibrary = true;
            topic.UpdatedAtUtc = DateTimeOffset.UtcNow;

            await dbContext.SaveChangesAsync(cancellationToken);
            await Override.Api.Search.SearchService.SyncTopicAsync(dbContext, topic.Id, cancellationToken, saveChanges: true);

            var st = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topic.Id)
                .GroupBy(l => l.TopicId)
                .Select(g => new
                {
                    ActivePublishedRevision = g.Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
                        .Select(l => (int?)l.Revision).FirstOrDefault(),
                    DraftCount = g.Count(l => l.Status == LessonStatuses.Draft),
                    TotalRevisions = g.Count()
                })
                .FirstOrDefaultAsync(cancellationToken);

            return Results.Ok(new AdminTopicDto(
                topic.Id, topic.Name, topic.Description, category.Id, category.Name,
                collection?.Id, collection?.Name, KnowledgeLibraryService.ParseTags(topic.TagsJson),
                topic.DisplayOrder, topic.IsArchived, topic.IsLegacy,
                st?.ActivePublishedRevision is not null ? "Available" : "Draft Only",
                st?.ActivePublishedRevision, st?.DraftCount ?? 0, st?.TotalRevisions ?? 0,
                topic.CreatedAtUtc, topic.UpdatedAtUtc,
                TopicScope: topic.TopicScope));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUpdateTopic");

        app.MapPost("/api/admin/topics/reorder", async (
            ReorderNodesRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (request.OrderedIds is null || request.OrderedIds.Count == 0)
            {
                return Results.NoContent();
            }

            var nodes = await dbContext.CatalogNodes
                .Where(n => n.NodeType == CatalogNodeTypes.Topic && request.OrderedIds.Contains(n.Id))
                .ToListAsync(cancellationToken);
            var map = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            var now = DateTimeOffset.UtcNow;
            var order = 1;
            foreach (var id in request.OrderedIds)
            {
                if (map.TryGetValue(id, out var node))
                {
                    node.DisplayOrder = order++;
                    node.UpdatedAtUtc = now;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminReorderTopics");

        app.MapPatch("/api/admin/topics/{id}/archive", async (
            string id,
            ArchiveToggleRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var topic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            topic.IsArchived = request.IsArchived;
            topic.UpdatedAtUtc = DateTimeOffset.UtcNow;

            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId.HasValue)
            {
                ContentLifecycleEndpoints.AddAuditLog(
                    dbContext,
                    adminUserId.Value,
                    request.IsArchived ? "ArchiveTopic" : "RestoreTopic",
                    "Topic",
                    topic.Id,
                    topic.Name,
                    null,
                    "Succeeded",
                    request.Reason,
                    null);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await Override.Api.Search.SearchService.SyncTopicAsync(dbContext, topic.Id, cancellationToken, saveChanges: true);

            return Results.Ok(new { topic.Id, topic.IsArchived });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminArchiveTopic");

        // =========================================================
        // Admin Content Schema V2.0 Validation & Import (Modes A & B)
        // =========================================================

        app.MapPost("/api/admin/lessons/v2/validate", async (
            HttpRequest request,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var results = new List<object>();

            if (request.HasFormContentType)
            {
                var form = await request.ReadFormAsync(cancellationToken);
                var files = form.Files;
                var targetTopicId = form["targetTopicId"].FirstOrDefault();
                if (string.IsNullOrWhiteSpace(targetTopicId)) targetTopicId = null;

                if (files.Count == 0)
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "No topic JSON files were uploaded.");
                }
                if (files.Count > LessonService.MaxBatchFiles)
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: $"Upload at most {LessonService.MaxBatchFiles} JSON files per batch.");
                }

                foreach (var file in files)
                {
                    if (file.Length == 0 || file.Length > LessonService.MaxLessonBytes)
                    {
                        results.Add(new
                        {
                            fileName = file.FileName,
                            valid = false,
                            errors = new[] { $"File '{file.FileName}' must be a non-empty .md or .json file up to 5 MB." },
                            warnings = Array.Empty<string>(),
                            duplicateWarnings = Array.Empty<DuplicateTopicWarning>(),
                            summary = (V2LessonValidationSummary?)null
                        });
                        continue;
                    }

                    await using var stream = file.OpenReadStream();
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms, cancellationToken);

                    var rawBytes = ms.ToArray();
                    var isMd = KnowledgeMarkdownParser.IsMarkdownFileName(file.FileName);
                    var validation = isMd
                        ? await KnowledgeLibraryService.ValidateUniversalMarkdownAsync(dbContext, rawBytes, targetTopicId, cancellationToken)
                        : await KnowledgeLibraryService.ValidateV2Async(dbContext, rawBytes, targetTopicId, cancellationToken);
                    results.Add(new
                    {
                        fileName = file.FileName,
                        sourceFormat = isMd ? "markdown" : "json",
                        valid = validation.Valid,
                        errors = validation.Errors,
                        warnings = validation.Warnings,
                        duplicateWarnings = validation.DuplicateWarnings,
                        summary = validation.Summary
                    });
                }
            }
            else
            {
                var payload = await request.ReadFromJsonAsync<V2ValidateJsonRequest>(cancellationToken);
                if (payload is null || string.IsNullOrWhiteSpace(payload.Content))
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Topic content is required.");
                }

                var fileName = string.IsNullOrWhiteSpace(payload.FileName) ? "topic.json" : payload.FileName.Trim();
                var bytes = System.Text.Encoding.UTF8.GetBytes(payload.Content);
                var isMd = KnowledgeMarkdownParser.IsMarkdownFileName(fileName);
                var validation = isMd
                    ? await KnowledgeLibraryService.ValidateUniversalMarkdownAsync(dbContext, bytes, payload.TargetTopicId, cancellationToken)
                    : await KnowledgeLibraryService.ValidateV2Async(dbContext, bytes, payload.TargetTopicId, cancellationToken);
                results.Add(new
                {
                    fileName,
                    sourceFormat = isMd ? "markdown" : "json",
                    valid = validation.Valid,
                    errors = validation.Errors,
                    warnings = validation.Warnings,
                    duplicateWarnings = validation.DuplicateWarnings,
                    summary = validation.Summary
                });
            }

            return Results.Ok(new { results });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
          .WithName("AdminValidateLessonsV2");

        app.MapPost("/api/admin/lessons/v2/import-new", async (
            HttpRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }

            var form = await request.ReadFormAsync(cancellationToken);
            var files = form.Files;
            var categoryId = form["categoryId"].FirstOrDefault()?.Trim() ?? string.Empty;
            var collectionId = form["collectionId"].FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(collectionId)) collectionId = null;
            var confirmDuplicate = string.Equals(form["confirmDuplicate"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(categoryId))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Target category is required.");
            }
            if (files.Count == 0)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Select at least one V2.0 JSON file.");
            }
            if (files.Count > LessonService.MaxBatchFiles)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: $"Upload at most {LessonService.MaxBatchFiles} JSON files per batch.");
            }

            var adminUserId = httpContext.User.GetUserId();
            var outcomes = new List<LessonImportOutcome>(files.Count);

            foreach (var file in files)
            {
                var isMd = KnowledgeMarkdownParser.IsMarkdownFileName(file.FileName);
                var isJson = file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                if (file.Length == 0 || file.Length > LessonService.MaxLessonBytes || (!isMd && !isJson))
                {
                    outcomes.Add(new LessonImportOutcome(
                        file.FileName, ImportStatuses.Failed, null, null, null, null, null,
                        [$"File '{file.FileName}' must be a non-empty .md or .json file up to 5 MB."],
                        [], "Invalid file type or size."));
                    continue;
                }

                await using var stream = file.OpenReadStream();
                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms, cancellationToken);

                byte[] payloadBytes;
                if (isMd)
                {
                    var parsed = KnowledgeMarkdownParser.Parse(ms.ToArray());
                    if (!parsed.IsValid || parsed.CanonicalJson is null)
                    {
                        outcomes.Add(new LessonImportOutcome(
                            file.FileName, ImportStatuses.Failed, null, null, parsed.Title, null, null,
                            parsed.Errors.Select(e => e.ToString()).ToArray(),
                            parsed.Warnings, "Universal Tagged Markdown validation failed."));
                        continue;
                    }
                    payloadBytes = System.Text.Encoding.UTF8.GetBytes(parsed.CanonicalJson);
                }
                else
                {
                    payloadBytes = ms.ToArray();
                }

                var outcome = await KnowledgeLibraryService.ImportNewTopicV2Async(
                    dbContext, payloadBytes, file.FileName, categoryId, collectionId, confirmDuplicate, adminUserId, cancellationToken);
                outcomes.Add(outcome);
            }

            return Results.Ok(new BulkLessonImportResponse(
                TotalFiles: outcomes.Count,
                SucceededCount: outcomes.Count(o => o.Status == ImportStatuses.Succeeded),
                NoOpCount: outcomes.Count(o => o.Status == ImportStatuses.NoOp),
                ConflictCount: outcomes.Count(o => o.Status == ImportStatuses.Conflict),
                FailedCount: outcomes.Count(o => o.Status == ImportStatuses.Failed),
                Results: outcomes));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
          .WithName("AdminImportNewTopicV2");

        app.MapPost("/api/admin/lessons/v2/import-revision", async (
            HttpRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            if (!request.HasFormContentType)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Expected multipart/form-data upload.");
            }

            var form = await request.ReadFormAsync(cancellationToken);
            var file = form.Files.FirstOrDefault();
            var topicId = form["topicId"].FirstOrDefault()?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(topicId))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Target topicId is required.");
            }
            var isMd = file is not null && KnowledgeMarkdownParser.IsMarkdownFileName(file.FileName);
            var isJson = file is not null && file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            if (file is null || file.Length == 0 || file.Length > LessonService.MaxLessonBytes || (!isMd && !isJson))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "A valid .md or .json file up to 5 MB is required.");
            }

            await using var stream = file.OpenReadStream();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, cancellationToken);

            byte[] payloadBytes;
            if (isMd)
            {
                var parsed = KnowledgeMarkdownParser.Parse(ms.ToArray());
                if (!parsed.IsValid || parsed.CanonicalJson is null)
                {
                    return Results.Json(new LessonImportOutcome(
                        file.FileName, ImportStatuses.Failed, null, topicId, parsed.Title, null, null,
                        parsed.Errors.Select(e => e.ToString()).ToArray(),
                        parsed.Warnings, "Universal Tagged Markdown validation failed."),
                        statusCode: StatusCodes.Status400BadRequest);
                }
                payloadBytes = System.Text.Encoding.UTF8.GetBytes(parsed.CanonicalJson);
            }
            else
            {
                payloadBytes = ms.ToArray();
            }

            var outcome = await KnowledgeLibraryService.ImportTopicRevisionV2Async(
                dbContext, payloadBytes, file.FileName, topicId, httpContext.User.GetUserId(), cancellationToken);

            var statusCode = outcome.Status switch
            {
                ImportStatuses.Conflict => StatusCodes.Status409Conflict,
                ImportStatuses.Failed => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status200OK
            };

            return Results.Json(outcome, statusCode: statusCode);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .DisableAntiforgery()
          .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(30 * 1024 * 1024))
          .WithName("AdminImportTopicRevisionV2");

        // =========================================================
        // Universal Knowledge Content Generation Prompt Endpoints
        // =========================================================

        app.MapGet("/api/prompts/knowledge-universal", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var prompt = await UniversalKnowledgePromptService.GetPublishedAsync(dbContext, cancellationToken);
            return prompt is null ? Results.NotFound() : Results.Ok(prompt);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetPublishedUniversalKnowledgePrompt");

        app.MapGet("/api/admin/prompts/knowledge-universal", async (
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var detail = await UniversalKnowledgePromptService.AdminGetDetailAsync(dbContext, cancellationToken);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetUniversalKnowledgePrompt");

        app.MapPost("/api/admin/prompts/knowledge-universal/validate", (
            UniversalKnowledgePromptValidateRequest request) =>
        {
            var result = UniversalKnowledgePromptService.ValidateTemplate(request.TemplateContent);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminValidateUniversalKnowledgePrompt");

        app.MapPost("/api/admin/prompts/knowledge-universal/drafts", async (
            UniversalKnowledgePromptDraftRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var (ok, status, err, validation, rev) = await UniversalKnowledgePromptService.SaveDraftAsync(
                dbContext, adminUserId.Value, request.Name, request.Description,
                request.TemplateContent ?? string.Empty, request.ChangeSummary, cancellationToken);
            return ok
                ? Results.Json(new { validation, revision = rev }, statusCode: status)
                : Results.Json(new { error = err, validation }, statusCode: status);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminSaveUniversalKnowledgePromptDraft");

        app.MapPost("/api/admin/prompts/knowledge-universal/revisions/{revisionId:guid}/publish", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var (ok, status, err, validation) = await UniversalKnowledgePromptService.PublishRevisionAsync(
                dbContext, adminUserId.Value, revisionId, cancellationToken);
            return ok
                ? Results.Ok(new { message = "Universal knowledge generation prompt published.", validation })
                : Results.Json(new { error = err, validation }, statusCode: status);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPublishUniversalKnowledgePrompt");

        app.MapPost("/api/admin/prompts/knowledge-universal/revisions/{revisionId:guid}/rollback", async (
            Guid revisionId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var (ok, status, err, rev) = await UniversalKnowledgePromptService.RollbackRevisionAsync(
                dbContext, adminUserId.Value, revisionId, cancellationToken);
            return ok
                ? Results.Ok(new { message = "Universal knowledge generation prompt rolled back.", revision = rev })
                : Results.Json(new { error = err }, statusCode: status);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRollbackUniversalKnowledgePrompt");

        return app;
    }
}

public sealed record LibraryCollectionSummaryDto(
    string Id,
    string CategoryId,
    string Name,
    string? Description,
    int DisplayOrder,
    int TopicCount);

public sealed record LibraryCategorySummaryDto(
    string Id,
    string Name,
    string? Description,
    int DisplayOrder,
    int CollectionCount,
    int TopicCount,
    IReadOnlyList<LibraryCollectionSummaryDto> Collections);

public sealed record LibraryOverviewDto(
    int ActiveCategories,
    int ActiveCollections,
    int ActivePublishedTopics,
    IReadOnlyList<LibraryCategorySummaryDto> Categories,
    IReadOnlyList<string> AvailableTags);

public sealed record LibraryTopicCardDto(
    string Id,
    string Title,
    string? Description,
    string? CategoryId,
    string? CategoryName,
    string? CollectionId,
    string? CollectionName,
    IReadOnlyList<string> Tags,
    int DisplayOrder,
    IReadOnlyList<string> AvailableLevels,
    int? EstimatedMinutes,
    int PublishedRevision,
    string ProgressStatus,
    bool IsMastered,
    bool IsBookmarked,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? TopicScope = null,
    int CompletedSections = 0,
    int TotalSections = 0,
    int ProgressPercent = 0,
    bool IsUniversal = false);

public sealed record AdminCategoryDto(
    string Id,
    string Name,
    string? Description,
    int DisplayOrder,
    bool IsArchived,
    bool IsLegacy,
    int CollectionCount,
    int TopicCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminCollectionDto(
    string Id,
    string CategoryId,
    string? CategoryName,
    string Name,
    string? Description,
    int DisplayOrder,
    bool IsArchived,
    bool IsLegacy,
    int TopicCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AdminLibraryStatsDto(
    int PublishedTopics,
    int DraftTopics,
    int ArchivedTopics,
    int DeletedTopics,
    int AvailableCategories,
    int AvailableCollections);

public sealed record AdminTopicDto(
    string Id,
    string Title,
    string? Description,
    string? CategoryId,
    string? CategoryName,
    string? CollectionId,
    string? CollectionName,
    IReadOnlyList<string> Tags,
    int DisplayOrder,
    bool IsArchived,
    bool IsLegacy,
    string Availability,
    int? ActivePublishedRevision,
    int DraftCount,
    int TotalRevisions,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string ContentStatus = "Draft",
    bool IsContentDeleted = false,
    Guid? ActivePublishedLessonId = null,
    int? LatestDraftRevision = null,
    Guid? LatestDraftLessonId = null,
    string? TopicScope = null);

public sealed record SaveCategoryRequest(
    string Name,
    string? Description = null,
    int? DisplayOrder = null);

public sealed record SaveCollectionRequest(
    string CategoryId,
    string Name,
    string? Description = null,
    int? DisplayOrder = null);

public sealed record SaveTopicRequest(
    string CategoryId,
    string? CollectionId,
    string Title,
    string? Description = null,
    string[]? Tags = null,
    int? DisplayOrder = null,
    string? TopicScope = null);

public sealed record ReorderNodesRequest(
    IReadOnlyList<string> OrderedIds);

public sealed record ArchiveToggleRequest(
    bool IsArchived,
    bool? Confirm = null,
    string? Reason = null);

public sealed record V2ValidateJsonRequest(
    string? FileName,
    string Content,
    string? TargetTopicId = null);

public sealed record UniversalKnowledgePromptValidateRequest(string? TemplateContent);

public sealed record UniversalKnowledgePromptDraftRequest(
    string? Name,
    string? Description,
    string? TemplateContent,
    string? ChangeSummary);
