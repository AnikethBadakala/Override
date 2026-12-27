using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Override.Api.Auth;
using Override.Api.Data;

namespace Override.Api.Learning;

public static class LearningEndpoints
{
    public static IEndpointRouteBuilder MapLearningEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // 1. Learning Progress
        // =========================================================

        app.MapGet("/api/learning/progress", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);

            var rawRows = await (
                from p in dbContext.UserTopicProgress.AsNoTracking()
                join t in dbContext.CatalogNodes.AsNoTracking() on p.TopicId equals t.Id
                where p.UserId == userId.Value
                orderby p.UpdatedAtUtc descending
                select new
                {
                    p.TopicId,
                    t.Name,
                    t.LearningTrack,
                    t.ModuleName,
                    p.DifficultyLevel,
                    p.LessonRevision,
                    p.Status,
                    p.NeedsRevision,
                    p.LastCompletedAtUtc,
                    p.UpdatedAtUtc
                }
            ).ToListAsync(cancellationToken);

            var topicIds = rawRows.Select(r => r.TopicId).Distinct(StringComparer.Ordinal).ToList();
            var activeLessons = topicIds.Count == 0
                ? []
                : await dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => topicIds.Contains(l.TopicId) && l.Status == LessonStatuses.Published && l.IsActivePublished)
                    .Select(l => new { l.TopicId, l.Revision, l.SchemaVersion, l.DocumentJson })
                    .ToListAsync(cancellationToken);
            var lessonMap = activeLessons.ToDictionary(l => l.TopicId, StringComparer.Ordinal);

            var sectionProgressRows = topicIds.Count == 0
                ? []
                : await dbContext.UserSectionProgress
                    .AsNoTracking()
                    .Where(s => s.UserId == userId.Value && topicIds.Contains(s.TopicId) && s.IsCompleted)
                    .Select(s => new { s.TopicId, s.DifficultyLevel, s.LessonRevision, s.SectionId })
                    .ToListAsync(cancellationToken);

            var rows = rawRows.Select(p =>
            {
                var hasLesson = lessonMap.TryGetValue(p.TopicId, out var lesson);
                var isUniversal = hasLesson && LearningService.IsUniversalSchema(lesson!.SchemaVersion);
                var isMastered = masteredSet.Contains(p.TopicId);

                int completedSecs = 0;
                int totalSecs = 0;
                int pct = 0;
                if (hasLesson)
                {
                    var matchingIds = sectionProgressRows
                        .Where(s =>
                            string.Equals(s.TopicId, p.TopicId, StringComparison.Ordinal)
                            && string.Equals(s.DifficultyLevel, isUniversal ? string.Empty : p.DifficultyLevel, StringComparison.OrdinalIgnoreCase)
                            && (isUniversal || s.LessonRevision == lesson!.Revision))
                        .Select(s => s.SectionId);
                    (completedSecs, totalSecs, pct) = LearningService.ComputeSectionProgress(
                        lesson!.DocumentJson,
                        isUniversal,
                        isUniversal ? string.Empty : p.DifficultyLevel,
                        matchingIds);
                }

                var effectiveStatus = isUniversal && totalSecs > 0 && completedSecs >= totalSecs
                    ? TopicProgressStatuses.Completed
                    : p.Status;

                if (effectiveStatus == TopicProgressStatuses.Completed && isMastered && totalSecs == 0)
                {
                    pct = 100;
                }

                return new TopicProgressSummaryDto(
                    p.TopicId,
                    p.Name,
                    p.LearningTrack,
                    p.ModuleName,
                    isUniversal ? string.Empty : p.DifficultyLevel,
                    hasLesson ? lesson!.Revision : p.LessonRevision,
                    effectiveStatus,
                    p.NeedsRevision,
                    isMastered,
                    p.LastCompletedAtUtc,
                    p.UpdatedAtUtc,
                    CompletedSections: completedSecs,
                    TotalSections: totalSecs,
                    ProgressPercent: pct,
                    IsUniversal: isUniversal);
            }).ToList();

            return Results.Ok(rows);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetMyLearningProgress");

        app.MapGet("/api/learning/progress/{topicId}", async (
            string topicId,
            string? level,
            int? revision,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var activeLesson = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.Revision, l.SchemaVersion, l.DocumentJson })
                .FirstOrDefaultAsync(cancellationToken);

            var isUniversal = activeLesson is not null
                              && Override.Api.Library.KnowledgeMarkdownParser.IsUniversalSchemaVersion(activeLesson.SchemaVersion);

            var difficulty = isUniversal
                ? string.Empty
                : string.IsNullOrWhiteSpace(level)
                    ? "beginner"
                    : level.Trim().ToLowerInvariant();

            var effectiveRevision = revision ?? activeLesson?.Revision ?? 1;

            var sectionQuery = dbContext.UserSectionProgress
                .AsNoTracking()
                .Where(s => s.UserId == userId.Value
                            && s.TopicId == topicId
                            && s.DifficultyLevel == difficulty
                            && s.IsCompleted);

            if (!isUniversal)
            {
                sectionQuery = sectionQuery.Where(s => s.LessonRevision == effectiveRevision);
            }

            var sectionRows = await sectionQuery
                .Select(s => s.SectionId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var completedSectionIds = sectionRows
                .Where(s => !LearningService.IsObjectiveKey(s))
                .ToArray();

            var completedObjectiveIndices = sectionRows
                .Where(LearningService.IsObjectiveKey)
                .Select(s => int.TryParse(s[LearningService.ObjectiveSectionPrefix.Length..], out var idx) ? idx : -1)
                .Where(idx => idx >= 0)
                .OrderBy(idx => idx)
                .ToArray();

            var allTopicProgress = await dbContext.UserTopicProgress
                .AsNoTracking()
                .Where(p => p.UserId == userId.Value && p.TopicId == topicId)
                .ToListAsync(cancellationToken);

            var passedLevels = allTopicProgress
                .Where(p => p.Status == TopicProgressStatuses.Completed)
                .Select(p => p.DifficultyLevel)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var currentLevelRow = allTopicProgress
                .FirstOrDefault(p => string.Equals(p.DifficultyLevel, difficulty, StringComparison.OrdinalIgnoreCase));

            var isMastered = false;
            if (activeLesson is not null)
            {
                if (isUniversal)
                {
                    using var uDoc = System.Text.Json.JsonDocument.Parse(activeLesson.DocumentJson);
                    var activeSectionIds = new HashSet<string>(
                        Override.Api.Lessons.LessonHierarchy.FlattenLevelSections(uDoc.RootElement)
                        .Select(s => s.SectionId),
                        StringComparer.Ordinal);
                    var doneCount = completedSectionIds.Count(id => activeSectionIds.Contains(id));
                    isMastered = activeSectionIds.Count > 0 && doneCount >= activeSectionIds.Count;
                }
                else
                {
                    var requiredLevels = Lessons.LessonService.ExtractLevels(activeLesson.DocumentJson);
                    var passedSet = passedLevels.ToHashSet(StringComparer.OrdinalIgnoreCase);
                    isMastered = requiredLevels.Length > 0 && requiredLevels.All(l => passedSet.Contains(l));
                }
            }

            var bestScore = await dbContext.AssessmentAttempts
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && a.TopicId == topicId && a.DifficultyLevel == difficulty)
                .Select(a => (int?)a.ScorePercent)
                .MaxAsync(cancellationToken) ?? 0;

            var lastVisit = await dbContext.UserActivity
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value
                            && a.ActivityType == ActivityTypes.SectionVisited
                            && a.ReferenceId != null
                            && a.ReferenceId.StartsWith($"{topicId}|{difficulty}|"))
                .OrderByDescending(a => a.OccurredAtUtc)
                .Select(a => a.ReferenceId)
                .FirstOrDefaultAsync(cancellationToken);

            var parsedPos = LearningService.ParsePositionReferenceId(lastVisit);

            var hierarchyProgress = activeLesson is not null
                ? Override.Api.Lessons.LessonHierarchy.ComputeLevelProgress(
                    activeLesson.DocumentJson,
                    difficulty,
                    completedSectionIds.ToHashSet(StringComparer.Ordinal))
                : null;

            return Results.Ok(new TopicProgressDetailDto(
                TopicId: topicId,
                DifficultyLevel: difficulty,
                LessonRevision: effectiveRevision,
                Status: currentLevelRow?.Status ?? TopicProgressStatuses.NotStarted,
                IsMastered: isMastered,
                CompletedSectionIds: completedSectionIds,
                CompletedObjectiveIndices: completedObjectiveIndices,
                LastVisitedSectionId: parsedPos?.SectionId,
                PassedLevels: passedLevels,
                LatestBestScorePercent: bestScore,
                HierarchyProgress: hierarchyProgress));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetTopicProgress");

        app.MapPut("/api/learning/progress/{topicId}/sections/{sectionId}", async (
            string topicId,
            string sectionId,
            ToggleSectionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            IOptions<LearningOptions> learningOptions,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(sectionId) || sectionId.Length > 120 || LearningService.IsObjectiveKey(sectionId))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["sectionId"] = ["Invalid section identifier."]
                });
            }

            var topicExists = await dbContext.CatalogNodes
                .AsNoTracking()
                .AnyAsync(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (!topicExists) return Results.NotFound();

            var activeLesson = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.Revision, l.SchemaVersion, l.DocumentJson })
                .FirstOrDefaultAsync(cancellationToken);

            var isUniversal = activeLesson is not null
                              && LearningService.IsUniversalSchema(activeLesson.SchemaVersion);

            var difficulty = LearningService.NormalizeDifficulty(isUniversal, request.DifficultyLevel);
            if (!isUniversal && !LearningService.IsValidLegacyDifficulty(difficulty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficultyLevel"] = ["Difficulty level must be beginner, intermediate, or advanced."]
                });
            }

            var revision = Math.Max(1, request.LessonRevision);
            var now = DateTimeOffset.UtcNow;

            var existing = await dbContext.UserSectionProgress
                .FirstOrDefaultAsync(
                    s => s.UserId == userId.Value
                         && s.TopicId == topicId
                         && s.DifficultyLevel == difficulty
                         && s.LessonRevision == revision
                         && s.SectionId == sectionId,
                    cancellationToken);

            if (existing is null)
            {
                existing = new UserSectionProgress
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    TopicId = topicId,
                    DifficultyLevel = difficulty,
                    LessonRevision = revision,
                    SectionId = sectionId,
                    IsCompleted = request.IsCompleted,
                    CompletedAtUtc = request.IsCompleted ? now : null,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserSectionProgress.Add(existing);
            }
            else
            {
                existing.IsCompleted = request.IsCompleted;
                existing.CompletedAtUtc = request.IsCompleted ? (existing.CompletedAtUtc ?? now) : null;
                existing.UpdatedAtUtc = now;
            }

            // Ensure topic progress row exists as InProgress (never downgrades Completed).
            var topicProgress = await dbContext.UserTopicProgress
                .FirstOrDefaultAsync(
                    p => p.UserId == userId.Value
                         && p.TopicId == topicId
                         && p.DifficultyLevel == difficulty,
                    cancellationToken);

            if (topicProgress is null)
            {
                topicProgress = new UserTopicProgress
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    TopicId = topicId,
                    DifficultyLevel = difficulty,
                    LessonRevision = revision,
                    Status = request.IsCompleted ? TopicProgressStatuses.InProgress : TopicProgressStatuses.NotStarted,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserTopicProgress.Add(topicProgress);
            }
            else if (topicProgress.Status == TopicProgressStatuses.NotStarted && request.IsCompleted)
            {
                topicProgress.Status = TopicProgressStatuses.InProgress;
                topicProgress.LessonRevision = revision;
                topicProgress.UpdatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            var xpAwarded = 0;
            var topicMasteredNow = false;
            if (request.IsCompleted)
            {
                var localDate = LearningService.ResolveUserLocalDate(request.LocalDate, request.TzOffsetMinutes);
                await LearningService.RecordActivityAsync(
                    dbContext,
                    userId.Value,
                    localDate,
                    ActivityTypes.SectionCompleted,
                    $"{topicId}|{difficulty}|{sectionId}",
                    minutesSpent: 3,
                    cancellationToken);

                var idempotencyKey = $"xp:section:{userId.Value}:{topicId}:{difficulty}:{sectionId}";
                var awarded = await LearningService.TryAwardXpAsync(
                    dbContext,
                    userId.Value,
                    learningOptions.Value.XpPerSection,
                    "Completed lesson section",
                    idempotencyKey,
                    $"{topicId}|{difficulty}|{sectionId}",
                    cancellationToken);

                if (awarded) xpAwarded += learningOptions.Value.XpPerSection;

                // Universal topics without a final assessment complete and master automatically
                // once all active leaf sections are completed.
                if (isUniversal && activeLesson is not null
                    && !LearningService.HasValidAssessment(activeLesson.DocumentJson, isUniversal: true, string.Empty))
                {
                    var completedSectionRows = await dbContext.UserSectionProgress
                        .AsNoTracking()
                        .Where(s => s.UserId == userId.Value
                                    && s.TopicId == topicId
                                    && s.DifficultyLevel == string.Empty
                                    && s.IsCompleted)
                        .Select(s => s.SectionId)
                        .Distinct()
                        .ToListAsync(cancellationToken);

                    var completedSet = completedSectionRows
                        .Where(id => !LearningService.IsObjectiveKey(id))
                        .ToHashSet(StringComparer.Ordinal);

                    var eval = LearningService.EvaluateUniversalCompletion(activeLesson.DocumentJson, completedSet);
                    if (eval.IsComplete)
                    {
                        var trackedProgress = await dbContext.UserTopicProgress
                            .FirstOrDefaultAsync(
                                p => p.UserId == userId.Value
                                     && p.TopicId == topicId
                                     && p.DifficultyLevel == string.Empty,
                                cancellationToken);

                        if (trackedProgress is not null && trackedProgress.Status != TopicProgressStatuses.Completed)
                        {
                            trackedProgress.Status = TopicProgressStatuses.Completed;
                            trackedProgress.NeedsRevision = false;
                            trackedProgress.LessonRevision = activeLesson.Revision;
                            trackedProgress.LastCompletedAtUtc = now;
                            trackedProgress.UpdatedAtUtc = now;
                            await dbContext.SaveChangesAsync(cancellationToken);
                        }

                        var masteryKey = $"xp:topic-mastered:{userId.Value}:{topicId}";
                        var awardedMastery = await LearningService.TryAwardXpAsync(
                            dbContext,
                            userId.Value,
                            learningOptions.Value.XpPerTopicMastered,
                            "Completed universal topic",
                            masteryKey,
                            topicId,
                            cancellationToken);

                        if (awardedMastery)
                        {
                            topicMasteredNow = true;
                            xpAwarded += learningOptions.Value.XpPerTopicMastered;
                            await LearningService.RecordActivityAsync(
                                dbContext,
                                userId.Value,
                                localDate,
                                ActivityTypes.TopicMastered,
                                topicId,
                                minutesSpent: 0,
                                cancellationToken);
                        }
                    }
                }
            }

            return Results.Ok(new
            {
                topicId,
                difficultyLevel = difficulty,
                lessonRevision = revision,
                sectionId,
                isCompleted = existing.IsCompleted,
                xpAwarded,
                topicMasteredNow
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ToggleSectionProgress");

        app.MapPut("/api/learning/progress/{topicId}/objectives/{objectiveIndex:int}", async (
            string topicId,
            int objectiveIndex,
            ToggleObjectiveRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            if (objectiveIndex is < 0 or > 100)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["objectiveIndex"] = ["Objective index out of range."]
                });
            }

            var topicExists = await dbContext.CatalogNodes
                .AsNoTracking()
                .AnyAsync(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (!topicExists) return Results.NotFound();

            var activeSchema = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => l.SchemaVersion)
                .FirstOrDefaultAsync(cancellationToken);

            var isUniversal = LearningService.IsUniversalSchema(activeSchema);
            var difficulty = LearningService.NormalizeDifficulty(isUniversal, request.DifficultyLevel);
            if (!isUniversal && !LearningService.IsValidLegacyDifficulty(difficulty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficultyLevel"] = ["Difficulty level must be beginner, intermediate, or advanced."]
                });
            }

            var revision = Math.Max(1, request.LessonRevision);
            var key = $"{LearningService.ObjectiveSectionPrefix}{objectiveIndex}";
            var now = DateTimeOffset.UtcNow;

            var existing = await dbContext.UserSectionProgress
                .FirstOrDefaultAsync(
                    s => s.UserId == userId.Value
                         && s.TopicId == topicId
                         && s.DifficultyLevel == difficulty
                         && s.LessonRevision == revision
                         && s.SectionId == key,
                    cancellationToken);

            if (existing is null)
            {
                existing = new UserSectionProgress
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    TopicId = topicId,
                    DifficultyLevel = difficulty,
                    LessonRevision = revision,
                    SectionId = key,
                    IsCompleted = request.IsCompleted,
                    CompletedAtUtc = request.IsCompleted ? now : null,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };
                dbContext.UserSectionProgress.Add(existing);
            }
            else
            {
                existing.IsCompleted = request.IsCompleted;
                existing.CompletedAtUtc = request.IsCompleted ? (existing.CompletedAtUtc ?? now) : null;
                existing.UpdatedAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                topicId,
                difficultyLevel = difficulty,
                lessonRevision = revision,
                objectiveIndex,
                isCompleted = existing.IsCompleted
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ToggleObjectiveProgress");

        app.MapPut("/api/learning/progress/{topicId}/position", async (
            string topicId,
            SavePositionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            if (string.IsNullOrWhiteSpace(request.SectionId) || request.SectionId.Length > 100)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["sectionId"] = ["Section ID is required."]
                });
            }

            var activeSchema = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => l.SchemaVersion)
                .FirstOrDefaultAsync(cancellationToken);

            var isUniversal = LearningService.IsUniversalSchema(activeSchema);
            var difficulty = isUniversal
                ? string.Empty
                : (request.DifficultyLevel?.Trim().ToLowerInvariant() ?? "beginner");
            if (!isUniversal && !LearningService.IsValidLegacyDifficulty(difficulty))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["difficultyLevel"] = ["Difficulty level must be beginner, intermediate, or advanced."]
                });
            }

            if (string.IsNullOrWhiteSpace(request.SectionId) || request.SectionId.Length > 100)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["sectionId"] = ["Section ID is required."]
                });
            }

            var refId = LearningService.BuildPositionReferenceId(
                topicId, difficulty, Math.Max(1, request.LessonRevision), request.SectionId.Trim());

            var now = DateTimeOffset.UtcNow;
            var latestVisit = await dbContext.UserActivity
                .Where(a => a.UserId == userId.Value
                            && a.ActivityType == ActivityTypes.SectionVisited
                            && a.ReferenceId != null
                            && a.ReferenceId.StartsWith($"{topicId}|{difficulty}|"))
                .OrderByDescending(a => a.OccurredAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (latestVisit is null)
            {
                dbContext.UserActivity.Add(new UserActivity
                {
                    Id = Guid.NewGuid(),
                    UserId = userId.Value,
                    ActivityDate = DateOnly.FromDateTime(now.UtcDateTime),
                    ActivityType = ActivityTypes.SectionVisited,
                    ReferenceId = refId,
                    MinutesSpent = 0,
                    OccurredAtUtc = now
                });
            }
            else
            {
                latestVisit.ReferenceId = refId;
                latestVisit.OccurredAtUtc = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SaveLearningPosition");

        // =========================================================
        // 2. Server-Side Assessments
        // =========================================================

        app.MapPost("/api/learning/assessments/{topicId}/submit", async (
            string topicId,
            SubmitAssessmentRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            IOptions<LearningOptions> learningOptions,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            try
            {
                var result = await LearningService.GradeAndRecordAssessmentAsync(
                    dbContext, userId.Value, topicId, request, learningOptions.Value, cancellationToken);

                if (result is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status404NotFound,
                        title: "No published lesson is available for this topic.");
                }

                return Results.Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: ex.Message);
            }
            catch (ArgumentException ex)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: ex.Message);
            }
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("SubmitAssessment");

        app.MapGet("/api/learning/assessments/history", async (
            int? page,
            int? pageSize,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 20, 1, 100);

            var query = dbContext.AssessmentAttempts
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value);

            var totalCount = await query.CountAsync(cancellationToken);

            var items = await (
                from a in query
                join t in dbContext.CatalogNodes.AsNoTracking() on a.TopicId equals t.Id
                orderby a.SubmittedAtUtc descending
                select new AssessmentAttemptSummaryDto(
                    a.Id,
                    a.TopicId,
                    t.Name,
                    a.DifficultyLevel,
                    a.LessonRevision,
                    a.ScorePercent,
                    a.PassPercent,
                    a.Passed,
                    a.CorrectCount,
                    a.TotalCount,
                    a.SubmittedAtUtc)
            )
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

            return Results.Ok(new PagedResponse<AssessmentAttemptSummaryDto>(items, totalCount, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetAssessmentHistory");

        // =========================================================
        // 3. Bookmarks (Topic, Difficulty, and Section levels)
        // =========================================================

        app.MapGet("/api/learning/bookmarks", async (
            string? q,
            string? categoryId,
            string? difficulty,
            string? type,
            string? sort,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var rows = await (
                from b in dbContext.Bookmarks.AsNoTracking()
                join t in dbContext.CatalogNodes.AsNoTracking() on b.TopicId equals t.Id
                where b.UserId == userId.Value
                orderby b.CreatedAtUtc descending
                select new
                {
                    b.Id,
                    b.TopicId,
                    t.Name,
                    t.CategoryId,
                    t.LearningTrack,
                    t.ModuleName,
                    t.IsArchived,
                    t.IsContentDeleted,
                    t.IsActiveLibrary,
                    b.BookmarkType,
                    b.DifficultyLevel,
                    b.SectionId,
                    b.SectionTitle,
                    b.HierarchyPath,
                    b.LessonRevision,
                    b.CreatedAtUtc
                }
            ).ToListAsync(cancellationToken);

            var topicIds = rows.Select(r => r.TopicId).Distinct(StringComparer.Ordinal).ToList();

            var activeLessons = topicIds.Count == 0
                ? []
                : await dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => topicIds.Contains(l.TopicId) && l.Status == LessonStatuses.Published && l.IsActivePublished)
                    .Select(l => new { l.TopicId, l.Revision, l.SchemaVersion, l.DocumentJson })
                    .ToListAsync(cancellationToken);
            var activeLessonMap = activeLessons.ToDictionary(l => l.TopicId, StringComparer.Ordinal);

            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);

            var progressRows = topicIds.Count == 0
                ? []
                : await dbContext.UserTopicProgress
                    .AsNoTracking()
                    .Where(p => p.UserId == userId.Value && topicIds.Contains(p.TopicId))
                    .ToListAsync(cancellationToken);

            var sectionProgressRows = topicIds.Count == 0
                ? []
                : await dbContext.UserSectionProgress
                    .AsNoTracking()
                    .Where(s => s.UserId == userId.Value && topicIds.Contains(s.TopicId) && s.IsCompleted)
                    .ToListAsync(cancellationToken);

            var result = rows.Select(r =>
            {
                var hasActiveLesson = activeLessonMap.TryGetValue(r.TopicId, out var activeLesson);
                var isPublishedAndActive = hasActiveLesson && r.IsActiveLibrary && !r.IsArchived;
                var effectiveSectionTitle = r.SectionTitle;
                var effectiveHierarchyPath = r.HierarchyPath;
                var sectionAvailable = true;
                var availability = "Available";

                if (r.IsContentDeleted || !hasActiveLesson || !r.IsActiveLibrary)
                {
                    availability = "Unavailable";
                    sectionAvailable = false;
                }
                else if (r.IsArchived)
                {
                    availability = "Archived";
                    sectionAvailable = false;
                }
                else if (string.Equals(r.BookmarkType, BookmarkTypes.Section, StringComparison.OrdinalIgnoreCase)
                         && !string.IsNullOrEmpty(r.SectionId))
                {
                    // Check revision compatibility against active published revision using stable sectionId.
                    var (resolvedTitle, resolvedPath) = Override.Api.Lessons.LessonHierarchy.FindSection(
                        activeLesson!.DocumentJson, r.DifficultyLevel, r.SectionId);
                    if (resolvedTitle is null)
                    {
                        availability = "SectionRemoved";
                        sectionAvailable = false;
                    }
                    else
                    {
                        effectiveSectionTitle = resolvedTitle;
                        effectiveHierarchyPath = resolvedPath ?? effectiveHierarchyPath;
                        sectionAvailable = true;
                    }
                }
                else if (string.Equals(r.BookmarkType, BookmarkTypes.Difficulty, StringComparison.OrdinalIgnoreCase)
                         && !string.IsNullOrEmpty(r.DifficultyLevel))
                {
                    var levels = Lessons.LessonService.ExtractLevels(activeLesson!.DocumentJson);
                    if (!levels.Contains(r.DifficultyLevel, StringComparer.OrdinalIgnoreCase))
                    {
                        availability = "Unavailable";
                        sectionAvailable = false;
                    }
                }

                // Compute learning progress summary
                var isMastered = masteredSet.Contains(r.TopicId);
                var topicProgs = progressRows.Where(p => string.Equals(p.TopicId, r.TopicId, StringComparison.Ordinal)).ToList();
                var progressStatus = TopicProgressStatuses.NotStarted;
                var progressPercent = 0;
                var isUniversalBookmark = hasActiveLesson && LearningService.IsUniversalSchema(activeLesson!.SchemaVersion);

                if (isUniversalBookmark)
                {
                    var totalSecs = CountLevelSections(activeLesson!.DocumentJson, string.Empty);
                    var doneSecs = sectionProgressRows
                        .Where(s => string.Equals(s.TopicId, r.TopicId, StringComparison.Ordinal)
                                    && s.DifficultyLevel == string.Empty
                                    && !LearningService.IsObjectiveKey(s.SectionId))
                        .Select(s => s.SectionId)
                        .Distinct(StringComparer.Ordinal)
                        .Count();
                    progressPercent = totalSecs > 0 ? Math.Clamp((int)Math.Round(doneSecs * 100.0 / totalSecs), 0, 100) : 0;
                    if (isMastered)
                    {
                        progressStatus = TopicProgressStatuses.Completed;
                        progressPercent = 100;
                    }
                    else if (doneSecs > 0 || topicProgs.Any(p => p.Status is TopicProgressStatuses.Completed or TopicProgressStatuses.InProgress))
                    {
                        progressStatus = TopicProgressStatuses.InProgress;
                    }
                }
                else if (!string.IsNullOrEmpty(r.DifficultyLevel))
                {
                    var lvlProg = topicProgs.FirstOrDefault(p => string.Equals(p.DifficultyLevel, r.DifficultyLevel, StringComparison.OrdinalIgnoreCase));
                    progressStatus = lvlProg?.Status ?? TopicProgressStatuses.NotStarted;
                    if (progressStatus == TopicProgressStatuses.Completed)
                    {
                        progressPercent = 100;
                    }
                    else if (isPublishedAndActive)
                    {
                        var totalSecs = CountLevelSections(activeLesson!.DocumentJson, r.DifficultyLevel);
                        var doneSecs = sectionProgressRows.Count(s =>
                            string.Equals(s.TopicId, r.TopicId, StringComparison.Ordinal)
                            && string.Equals(s.DifficultyLevel, r.DifficultyLevel, StringComparison.OrdinalIgnoreCase)
                            && s.LessonRevision == activeLesson.Revision
                            && !LearningService.IsObjectiveKey(s.SectionId));
                        progressPercent = totalSecs > 0 ? Math.Clamp((int)Math.Round(doneSecs * 100.0 / totalSecs), 0, 100) : 0;
                    }
                }
                else
                {
                    if (isMastered)
                    {
                        progressStatus = TopicProgressStatuses.Completed;
                        progressPercent = 100;
                    }
                    else if (topicProgs.Any(p => p.Status is TopicProgressStatuses.Completed or TopicProgressStatuses.InProgress))
                    {
                        progressStatus = TopicProgressStatuses.InProgress;
                        var completedCount = topicProgs.Count(p => p.Status == TopicProgressStatuses.Completed);
                        var totalLevels = isPublishedAndActive ? Lessons.LessonService.ExtractLevels(activeLesson!.DocumentJson).Length : 3;
                        progressPercent = totalLevels > 0 ? Math.Clamp((int)Math.Round(completedCount * 100.0 / totalLevels), 0, 100) : 0;
                        if (progressPercent == 0) progressPercent = 15;
                    }
                }

                return new BookmarkDto(
                    Id: r.Id,
                    TopicId: r.TopicId,
                    TopicTitle: r.Name,
                    TrackName: r.LearningTrack,
                    ModuleName: r.ModuleName,
                    Availability: availability,
                    CreatedAtUtc: r.CreatedAtUtc,
                    BookmarkType: string.IsNullOrWhiteSpace(r.BookmarkType) ? BookmarkTypes.Topic : r.BookmarkType,
                    DifficultyLevel: r.DifficultyLevel,
                    SectionId: r.SectionId,
                    SectionTitle: effectiveSectionTitle,
                    LessonRevision: r.LessonRevision,
                    ActiveRevision: isPublishedAndActive ? activeLesson!.Revision : null,
                    SectionAvailable: sectionAvailable,
                    CategoryId: r.CategoryId,
                    ProgressStatus: progressStatus,
                    ProgressPercent: progressPercent,
                    IsMastered: isMastered,
                    HierarchyPath: effectiveHierarchyPath);
            }).AsEnumerable();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                result = result.Where(b =>
                    b.TopicTitle.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || (b.SectionTitle is not null && b.SectionTitle.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (b.TrackName is not null && b.TrackName.Contains(term, StringComparison.OrdinalIgnoreCase))
                    || (b.ModuleName is not null && b.ModuleName.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            if (!string.IsNullOrWhiteSpace(categoryId))
            {
                var cid = categoryId.Trim();
                result = result.Where(b => string.Equals(b.CategoryId, cid, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(difficulty))
            {
                var diff = difficulty.Trim().ToLowerInvariant();
                result = result.Where(b => string.Equals(b.DifficultyLevel, diff, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(type))
            {
                var bmType = type.Trim().ToLowerInvariant();
                result = result.Where(b => string.Equals(b.BookmarkType, bmType, StringComparison.OrdinalIgnoreCase));
            }

            var ordered = string.Equals(sort?.Trim(), "alpha", StringComparison.OrdinalIgnoreCase)
                ? result.OrderBy(b => b.TopicTitle, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.SectionTitle, StringComparer.OrdinalIgnoreCase)
                : result.OrderByDescending(b => b.CreatedAtUtc);

            return Results.Ok(ordered.ToList());
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListBookmarks");

        app.MapPost("/api/learning/bookmarks", async (
            CreateBookmarkRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var topicId = request.TopicId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(topicId))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["topicId"] = ["Topic identifier is required."]
                });
            }

            var bmType = string.IsNullOrWhiteSpace(request.BookmarkType)
                ? BookmarkTypes.Topic
                : request.BookmarkType.Trim().ToLowerInvariant();

            if (bmType is not (BookmarkTypes.Topic or BookmarkTypes.Difficulty or BookmarkTypes.Section))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["bookmarkType"] = ["Bookmark type must be topic, difficulty, or section."]
                });
            }

            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic)
                .Select(n => new { n.Id, n.Name, n.CategoryId, n.LearningTrack, n.ModuleName, n.IsArchived, n.IsActiveLibrary })
                .FirstOrDefaultAsync(cancellationToken);
            if (topic is null) return Results.NotFound();

            var activeLesson = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.Revision, l.SchemaVersion, l.DocumentJson })
                .FirstOrDefaultAsync(cancellationToken);

            var isUniversal = activeLesson is not null && LearningService.IsUniversalSchema(activeLesson.SchemaVersion);

            string? difficultyLevel = null;
            string? sectionId = null;
            string? sectionTitle = null;
            string targetKey = "topic";

            if (bmType == BookmarkTypes.Difficulty)
            {
                if (isUniversal)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["bookmarkType"] = ["Universal topics do not have difficulty levels. Bookmark the topic or a section instead."]
                    });
                }
                difficultyLevel = request.DifficultyLevel?.Trim().ToLowerInvariant();
                if (!LearningService.IsValidLegacyDifficulty(difficultyLevel ?? string.Empty))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["difficultyLevel"] = ["Difficulty level must be beginner, intermediate, or advanced."]
                    });
                }

                targetKey = $"difficulty:{difficultyLevel}";
            }
            else if (bmType == BookmarkTypes.Section)
            {
                if (isUniversal)
                {
                    difficultyLevel = string.Empty;
                }
                else
                {
                    difficultyLevel = request.DifficultyLevel?.Trim().ToLowerInvariant();
                    if (!LearningService.IsValidLegacyDifficulty(difficultyLevel ?? string.Empty))
                    {
                        return Results.ValidationProblem(new Dictionary<string, string[]>
                        {
                            ["difficultyLevel"] = ["Difficulty level must be beginner, intermediate, or advanced."]
                        });
                    }
                }
            }

            if (bmType == BookmarkTypes.Section)
            {
                sectionId = request.SectionId?.Trim();
                if (string.IsNullOrWhiteSpace(sectionId) || sectionId.Length > 120)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["sectionId"] = ["A valid section identifier is required for section bookmarks."]
                    });
                }
                sectionTitle = string.IsNullOrWhiteSpace(request.SectionTitle)
                    ? sectionId
                    : request.SectionTitle.Trim()[..Math.Min(500, request.SectionTitle.Trim().Length)];
                targetKey = $"section:{difficultyLevel}:{sectionId}";
                if (targetKey.Length > 200) targetKey = targetKey[..200];
            }

            var isAvailable = activeLesson is not null && topic.IsActiveLibrary && !topic.IsArchived;
            string? hierarchyPath = string.IsNullOrWhiteSpace(request.HierarchyPath)
                ? null
                : request.HierarchyPath.Trim()[..Math.Min(1000, request.HierarchyPath.Trim().Length)];
            if (bmType == BookmarkTypes.Section && activeLesson is not null && sectionId is not null)
            {
                var (resolvedTitle, resolvedPath) = Override.Api.Lessons.LessonHierarchy.FindSection(activeLesson.DocumentJson, difficultyLevel, sectionId);
                if (resolvedTitle is not null)
                {
                    sectionTitle = resolvedTitle;
                }
                if (resolvedPath is not null)
                {
                    hierarchyPath = resolvedPath.Length > 1000 ? resolvedPath[..1000] : resolvedPath;
                }
            }

            var existing = await dbContext.Bookmarks
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    b => b.UserId == userId.Value && b.TopicId == topicId && b.TargetKey == targetKey,
                    cancellationToken);

            if (existing is not null)
            {
                return Results.Ok(new BookmarkDto(
                    existing.Id, topic.Id, topic.Name, topic.LearningTrack, topic.ModuleName,
                    isAvailable ? "Available" : (topic.IsArchived ? "Archived" : "Unavailable"),
                    existing.CreatedAtUtc, existing.BookmarkType, existing.DifficultyLevel,
                    existing.SectionId, existing.SectionTitle, existing.LessonRevision,
                    activeLesson?.Revision, isAvailable, topic.CategoryId,
                    HierarchyPath: existing.HierarchyPath ?? hierarchyPath));
            }

            var bm = new Bookmark
            {
                Id = Guid.NewGuid(),
                UserId = userId.Value,
                TopicId = topicId,
                BookmarkType = bmType,
                DifficultyLevel = difficultyLevel,
                SectionId = sectionId,
                SectionTitle = sectionTitle,
                HierarchyPath = hierarchyPath,
                LessonRevision = request.LessonRevision ?? activeLesson?.Revision,
                TargetKey = targetKey,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.Bookmarks.Add(bm);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/learning/bookmarks/item/{bm.Id}", new BookmarkDto(
                bm.Id, topic.Id, topic.Name, topic.LearningTrack, topic.ModuleName,
                isAvailable ? "Available" : (topic.IsArchived ? "Archived" : "Unavailable"),
                bm.CreatedAtUtc, bm.BookmarkType, bm.DifficultyLevel,
                bm.SectionId, bm.SectionTitle, bm.LessonRevision,
                activeLesson?.Revision, isAvailable, topic.CategoryId,
                HierarchyPath: bm.HierarchyPath));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("CreateBookmark");

        app.MapPost("/api/learning/bookmarks/{topicId}", async (
            string topicId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.Id == topicId && n.NodeType == CatalogNodeTypes.Topic)
                .Select(n => new { n.Id, n.Name, n.CategoryId, n.LearningTrack, n.ModuleName, n.IsArchived, n.IsActiveLibrary })
                .FirstOrDefaultAsync(cancellationToken);
            if (topic is null) return Results.NotFound();

            var existing = await dbContext.Bookmarks
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.UserId == userId.Value && b.TopicId == topicId && b.TargetKey == "topic", cancellationToken);

            var activeLesson = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => l.TopicId == topicId && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => new { l.Revision })
                .FirstOrDefaultAsync(cancellationToken);
            var isAvailable = activeLesson is not null && topic.IsActiveLibrary && !topic.IsArchived;

            if (existing is not null)
            {
                return Results.Ok(new BookmarkDto(
                    existing.Id, topic.Id, topic.Name, topic.LearningTrack, topic.ModuleName,
                    isAvailable ? "Available" : (topic.IsArchived ? "Archived" : "Unavailable"),
                    existing.CreatedAtUtc, BookmarkTypes.Topic, null, null, null, existing.LessonRevision,
                    activeLesson?.Revision, isAvailable, topic.CategoryId));
            }

            var bm = new Bookmark
            {
                Id = Guid.NewGuid(),
                UserId = userId.Value,
                TopicId = topicId,
                BookmarkType = BookmarkTypes.Topic,
                TargetKey = "topic",
                LessonRevision = activeLesson?.Revision,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };
            dbContext.Bookmarks.Add(bm);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/learning/bookmarks/{topicId}", new BookmarkDto(
                bm.Id, topic.Id, topic.Name, topic.LearningTrack, topic.ModuleName,
                isAvailable ? "Available" : (topic.IsArchived ? "Archived" : "Unavailable"),
                bm.CreatedAtUtc, BookmarkTypes.Topic, null, null, null, bm.LessonRevision,
                activeLesson?.Revision, isAvailable, topic.CategoryId));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("AddBookmark");

        app.MapDelete("/api/learning/bookmarks/item/{bookmarkId:guid}", async (
            Guid bookmarkId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var existing = await dbContext.Bookmarks
                .FirstOrDefaultAsync(b => b.Id == bookmarkId && b.UserId == userId.Value, cancellationToken);
            if (existing is null)
            {
                return Results.NotFound();
            }

            dbContext.Bookmarks.Remove(existing);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("RemoveBookmarkById");

        app.MapDelete("/api/learning/bookmarks/{topicId}", async (
            string topicId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var existing = await dbContext.Bookmarks
                .FirstOrDefaultAsync(b => b.UserId == userId.Value && b.TopicId == topicId && b.TargetKey == "topic", cancellationToken);
            if (existing is not null)
            {
                dbContext.Bookmarks.Remove(existing);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("RemoveBookmark");

        // =========================================================
        // 4. Personal Notes (CRUD + Ownership Enforced)
        // =========================================================

        app.MapGet("/api/learning/notes", async (
            string? topicId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var query = dbContext.PersonalNotes
                .AsNoTracking()
                .Where(n => n.UserId == userId.Value);

            if (!string.IsNullOrWhiteSpace(topicId))
            {
                var trimmed = topicId.Trim();
                query = query.Where(n => n.TopicId == trimmed);
            }

            var items = await (
                from n in query
                join t in dbContext.CatalogNodes.AsNoTracking() on n.TopicId equals t.Id
                orderby n.UpdatedAtUtc descending
                select new PersonalNoteDto(
                    n.Id, n.TopicId, t.Name, n.SectionId, n.Content, n.CreatedAtUtc, n.UpdatedAtUtc)
            ).ToListAsync(cancellationToken);

            return Results.Ok(items);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListNotes");

        app.MapPost("/api/learning/notes", async (
            CreateNoteRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var content = request.Content?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(content))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["content"] = ["Note content is required."]
                });
            }

            if (content.Length > 10_000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["content"] = ["Note content must be 10,000 characters or fewer."]
                });
            }

            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(n => n.Id == request.TopicId && n.NodeType == CatalogNodeTypes.Topic)
                .Select(n => new { n.Id, n.Name })
                .FirstOrDefaultAsync(cancellationToken);
            if (topic is null) return Results.NotFound();

            var sectionId = string.IsNullOrWhiteSpace(request.SectionId) ? null : request.SectionId.Trim();
            if (sectionId is not null && sectionId.Length > 120)
            {
                sectionId = sectionId[..120];
            }

            var now = DateTimeOffset.UtcNow;
            var note = new PersonalNote
            {
                Id = Guid.NewGuid(),
                UserId = userId.Value,
                TopicId = topic.Id,
                SectionId = sectionId,
                Content = content,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            dbContext.PersonalNotes.Add(note);
            await dbContext.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/learning/notes/{note.Id}", new PersonalNoteDto(
                note.Id, topic.Id, topic.Name, note.SectionId, note.Content, note.CreatedAtUtc, note.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("CreateNote");

        app.MapPut("/api/learning/notes/{noteId:guid}", async (
            Guid noteId,
            UpdateNoteRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var content = request.Content?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(content))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["content"] = ["Note content is required."]
                });
            }

            if (content.Length > 10_000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["content"] = ["Note content must be 10,000 characters or fewer."]
                });
            }

            var note = await dbContext.PersonalNotes
                .FirstOrDefaultAsync(n => n.Id == noteId && n.UserId == userId.Value, cancellationToken);
            if (note is null) return Results.NotFound();

            note.Content = content;
            if (request.SectionId is not null)
            {
                var trimmed = request.SectionId.Trim();
                note.SectionId = trimmed.Length == 0 ? null : (trimmed.Length > 120 ? trimmed[..120] : trimmed);
            }
            note.UpdatedAtUtc = DateTimeOffset.UtcNow;

            await dbContext.SaveChangesAsync(cancellationToken);

            var topicTitle = await dbContext.CatalogNodes
                .AsNoTracking()
                .Where(t => t.Id == note.TopicId)
                .Select(t => t.Name)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

            return Results.Ok(new PersonalNoteDto(
                note.Id, note.TopicId, topicTitle, note.SectionId, note.Content, note.CreatedAtUtc, note.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("UpdateNote");

        app.MapDelete("/api/learning/notes/{noteId:guid}", async (
            Guid noteId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var note = await dbContext.PersonalNotes
                .FirstOrDefaultAsync(n => n.Id == noteId && n.UserId == userId.Value, cancellationToken);
            if (note is null) return Results.NotFound();

            dbContext.PersonalNotes.Remove(note);
            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("DeleteNote");

        // =========================================================
        // 5. Learning Roadmaps (Backed by Existing Catalog Tracks)
        // =========================================================

        app.MapGet("/api/learning/roadmaps", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            await LearningService.EnsureCatalogRoadmapsAsync(dbContext, cancellationToken);

            var roadmaps = await BuildRoadmapSummariesAsync(dbContext, userId.Value, enrolledOnly: false, cancellationToken);
            return Results.Ok(roadmaps);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListRoadmaps");

        app.MapGet("/api/learning/roadmaps/{roadmapId:guid}", async (
            Guid roadmapId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var roadmap = await dbContext.Roadmaps
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == roadmapId && r.IsPublished, cancellationToken);
            if (roadmap is null) return Results.NotFound();

            var isEnrolled = await dbContext.UserRoadmaps
                .AsNoTracking()
                .AnyAsync(ur => ur.UserId == userId.Value && ur.RoadmapId == roadmapId, cancellationToken);

            var rtRows = await (
                from rt in dbContext.RoadmapTopics.AsNoTracking()
                join t in dbContext.CatalogNodes.AsNoTracking() on rt.TopicId equals t.Id
                where rt.RoadmapId == roadmapId
                orderby rt.SortOrder
                select new
                {
                    rt.TopicId,
                    t.Sequence,
                    t.Name,
                    t.ModuleName,
                    rt.SortOrder,
                    rt.IsRequired
                }
            ).ToListAsync(cancellationToken);

            var topicIds = rtRows.Select(x => x.TopicId).ToList();

            var activeLessons = await dbContext.Lessons
                .AsNoTracking()
                .Where(l => topicIds.Contains(l.TopicId) && l.Status == LessonStatuses.Published && l.IsActivePublished)
                .Select(l => l.TopicId)
                .ToListAsync(cancellationToken);
            var availableSet = activeLessons.ToHashSet(StringComparer.Ordinal);

            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);

            var progressRows = await dbContext.UserTopicProgress
                .AsNoTracking()
                .Where(p => p.UserId == userId.Value && topicIds.Contains(p.TopicId))
                .GroupBy(p => p.TopicId)
                .Select(g => new
                {
                    TopicId = g.Key,
                    AnyCompleted = g.Any(x => x.Status == TopicProgressStatuses.Completed),
                    AnyInProgress = g.Any(x => x.Status == TopicProgressStatuses.InProgress)
                })
                .ToListAsync(cancellationToken);
            var progMap = progressRows.ToDictionary(x => x.TopicId, StringComparer.Ordinal);

            var prereqEdges = await dbContext.CatalogPrerequisites
                .AsNoTracking()
                .Where(p => topicIds.Contains(p.NodeId))
                .Join(
                    dbContext.CatalogNodes.AsNoTracking().Where(n => n.NodeType != CatalogNodeTypes.SourceRecord),
                    p => p.PrerequisiteNodeId,
                    n => n.Id,
                    (p, n) => new { p.NodeId, n.Name })
                .ToListAsync(cancellationToken);
            var prereqMap = prereqEdges
                .GroupBy(x => x.NodeId, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Name).ToArray(), StringComparer.Ordinal);

            var items = rtRows.Select(r =>
            {
                var isMastered = masteredSet.Contains(r.TopicId);
                var status = isMastered
                    ? TopicProgressStatuses.Completed
                    : progMap.TryGetValue(r.TopicId, out var pr)
                        ? (pr.AnyCompleted || pr.AnyInProgress ? TopicProgressStatuses.InProgress : TopicProgressStatuses.NotStarted)
                        : TopicProgressStatuses.NotStarted;

                return new RoadmapTopicItemDto(
                    TopicId: r.TopicId,
                    Sequence: r.Sequence,
                    Title: r.Name,
                    ModuleName: r.ModuleName,
                    SortOrder: r.SortOrder,
                    IsRequired: r.IsRequired,
                    Availability: availableSet.Contains(r.TopicId) ? "Available" : "Coming Soon",
                    ProgressStatus: status,
                    IsMastered: isMastered,
                    PrerequisiteNames: prereqMap.GetValueOrDefault(r.TopicId) ?? []);
            }).ToList();

            var availableCount = items.Count(i => i.Availability == "Available");
            var completedCount = items.Count(i => i.IsMastered);
            var pct = availableCount > 0 ? (int)Math.Round(completedCount * 100.0 / availableCount) : 0;
            var next = items.FirstOrDefault(i => i.Availability == "Available" && !i.IsMastered);

            return Results.Ok(new RoadmapDetailDto(
                Id: roadmap.Id,
                Title: roadmap.Title,
                Description: roadmap.Description,
                IsEnrolled: isEnrolled,
                TotalTopics: items.Count,
                AvailableTopics: availableCount,
                CompletedTopics: completedCount,
                ProgressPercent: Math.Clamp(pct, 0, 100),
                NextTopicId: next?.TopicId,
                NextTopicTitle: next?.Title,
                Topics: items));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetRoadmapDetail");

        app.MapPost("/api/learning/roadmaps/{roadmapId:guid}/enroll", async (
            Guid roadmapId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var exists = await dbContext.Roadmaps
                .AsNoTracking()
                .AnyAsync(r => r.Id == roadmapId && r.IsPublished, cancellationToken);
            if (!exists) return Results.NotFound();

            var enrolled = await dbContext.UserRoadmaps
                .AsNoTracking()
                .AnyAsync(ur => ur.UserId == userId.Value && ur.RoadmapId == roadmapId, cancellationToken);

            if (!enrolled)
            {
                var now = DateTimeOffset.UtcNow;
                dbContext.UserRoadmaps.Add(new UserRoadmap
                {
                    UserId = userId.Value,
                    RoadmapId = roadmapId,
                    EnrolledAtUtc = now,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                });
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new { roadmapId, isEnrolled = true });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("EnrollRoadmap");

        app.MapDelete("/api/learning/roadmaps/{roadmapId:guid}/enroll", async (
            Guid roadmapId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var enrollment = await dbContext.UserRoadmaps
                .FirstOrDefaultAsync(ur => ur.UserId == userId.Value && ur.RoadmapId == roadmapId, cancellationToken);

            if (enrollment is not null)
            {
                dbContext.UserRoadmaps.Remove(enrollment);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("LeaveRoadmap");

        // =========================================================
        // 6. Revision System (Spaced Repetition)
        // =========================================================

        app.MapGet("/api/learning/revisions", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var items = await BuildRevisionItemsAsync(dbContext, userId.Value, cancellationToken);
            return Results.Ok(new
            {
                overdueCount = items.Count(i => i.Status == "overdue"),
                dueCount = items.Count(i => i.Status == "due"),
                upcomingCount = items.Count(i => i.Status == "upcoming"),
                items
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListRevisions");

        app.MapPost("/api/learning/revisions/{revisionId:guid}/complete", async (
            Guid revisionId,
            CompleteRevisionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            IOptions<LearningOptions> learningOptions,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var rating = request.Rating?.Trim().ToLowerInvariant() ?? string.Empty;
            if (rating is not ("again" or "hard" or "good" or "easy"))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["rating"] = ["Rating must be again, hard, good, or easy."]
                });
            }

            var schedule = await dbContext.RevisionSchedules
                .FirstOrDefaultAsync(r => r.Id == revisionId && r.UserId == userId.Value, cancellationToken);
            if (schedule is null) return Results.NotFound();

            var now = DateTimeOffset.UtcNow;
            var (nextInterval, nextEase, nextReps) = LearningService.ComputeNextRevision(
                schedule.IntervalDays, schedule.EaseFactor, schedule.RepetitionCount, rating);

            schedule.IntervalDays = nextInterval;
            schedule.EaseFactor = nextEase;
            schedule.RepetitionCount = nextReps;
            schedule.LastReviewedAtUtc = now;
            schedule.DueAtUtc = now.AddDays(nextInterval);
            schedule.Reason = rating == "again" ? "NeedsReview" : "SpacedRepetition";
            schedule.UpdatedAtUtc = now;

            await dbContext.SaveChangesAsync(cancellationToken);

            var localDate = LearningService.ResolveUserLocalDate(request.LocalDate, request.TzOffsetMinutes);
            await LearningService.RecordActivityAsync(
                dbContext,
                userId.Value,
                localDate,
                ActivityTypes.RevisionCompleted,
                $"{schedule.TopicId}|{schedule.DifficultyLevel}",
                minutesSpent: 5,
                cancellationToken);

            var xpKey = $"xp:revision:{userId.Value}:{schedule.Id}:{localDate:yyyy-MM-dd}";
            var awarded = await LearningService.TryAwardXpAsync(
                dbContext,
                userId.Value,
                learningOptions.Value.XpPerRevisionCompleted,
                $"Completed scheduled revision ({rating})",
                xpKey,
                $"{schedule.TopicId}|{schedule.DifficultyLevel}",
                cancellationToken);

            return Results.Ok(new
            {
                id = schedule.Id,
                nextDueAtUtc = schedule.DueAtUtc,
                intervalDays = schedule.IntervalDays,
                easeFactor = schedule.EaseFactor,
                repetitionCount = schedule.RepetitionCount,
                xpAwarded = awarded ? learningOptions.Value.XpPerRevisionCompleted : 0
            });
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("CompleteRevision");

        // =========================================================
        // 7. Gamification & Dashboard Summary
        // =========================================================

        app.MapGet("/api/learning/dashboard", async (
            DateOnly? localDate,
            int? tzOffsetMinutes,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            IOptions<LearningOptions> learningOptions,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var today = LearningService.ResolveUserLocalDate(localDate, tzOffsetMinutes);

            var totalXp = await dbContext.UserXpTransactions
                .AsNoTracking()
                .Where(t => t.UserId == userId.Value)
                .SumAsync(t => (int?)t.Amount, cancellationToken) ?? 0;

            var (level, currentLevelXp, nextLevelXp, levelPct) =
                LearningService.ComputeLevel(totalXp, learningOptions.Value.XpPerLevel);

            var meaningfulActivities = await dbContext.UserActivity
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && ActivityTypes.MeaningfulTypes.Contains(a.ActivityType))
                .OrderByDescending(a => a.OccurredAtUtc)
                .Select(a => new { a.Id, a.ActivityDate, a.ActivityType, a.ReferenceId, a.MinutesSpent, a.OccurredAtUtc })
                .ToListAsync(cancellationToken);

            var (currentStreak, longestStreak) = LearningService.ComputeStreaks(
                meaningfulActivities.Select(a => a.ActivityDate), today);

            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);
            var completedLevelsCount = await dbContext.UserTopicProgress
                .AsNoTracking()
                .CountAsync(p => p.UserId == userId.Value && p.Status == TopicProgressStatuses.Completed, cancellationToken);

            var activeCategoriesCount = await dbContext.CatalogNodes
                .AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Track && n.IsActiveLibrary && !n.IsArchived, cancellationToken);

            var activeTopicsCount = await dbContext.CatalogNodes
                .AsNoTracking()
                .CountAsync(n => n.NodeType == CatalogNodeTypes.Topic && n.IsActiveLibrary && !n.IsArchived, cancellationToken);

            var activePublishedTopicIds = await (
                from l in dbContext.Lessons.AsNoTracking()
                join t in dbContext.CatalogNodes.AsNoTracking() on l.TopicId equals t.Id
                where l.Status == LessonStatuses.Published
                      && l.IsActivePublished
                      && t.NodeType == CatalogNodeTypes.Topic
                      && t.IsActiveLibrary
                      && !t.IsArchived
                select l.TopicId
            ).Distinct().ToListAsync(cancellationToken);

            var totalPublishedLessons = activePublishedTopicIds.Count;
            var activePublishedSet = activePublishedTopicIds.ToHashSet(StringComparer.Ordinal);
            var activeMasteredCount = masteredSet.Count(id => activePublishedSet.Contains(id));

            var inProgressTopicIds = await dbContext.UserTopicProgress
                .AsNoTracking()
                .Where(p => p.UserId == userId.Value && p.Status == TopicProgressStatuses.InProgress)
                .Select(p => p.TopicId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var topicsInProgressCount = inProgressTopicIds.Count(id => !masteredSet.Contains(id));

            var overallPct = totalPublishedLessons > 0
                ? (int)Math.Round(activeMasteredCount * 100.0 / totalPublishedLessons)
                : 0;

            // Weekly activity (last 7 user-local days).
            var weekly = new List<WeeklyActivityDayDto>(7);
            for (var offset = 6; offset >= 0; offset--)
            {
                var date = today.AddDays(-offset);
                var dayItems = meaningfulActivities.Where(a => a.ActivityDate == date).ToList();
                weekly.Add(new WeeklyActivityDayDto(
                    Day: date.DayOfWeek.ToString()[..3],
                    Date: date,
                    Minutes: dayItems.Sum(x => x.MinutesSpent),
                    Count: dayItems.Count));
            }

            // Continue learning (most recent visited position or in-progress topic).
            ContinueLearningDto? continueLearning = null;
            var latestPosRef = await dbContext.UserActivity
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && a.ActivityType == ActivityTypes.SectionVisited && a.ReferenceId != null)
                .OrderByDescending(a => a.OccurredAtUtc)
                .Select(a => a.ReferenceId)
                .FirstOrDefaultAsync(cancellationToken);

            var parsedPos = LearningService.ParsePositionReferenceId(latestPosRef);
            if (parsedPos is not null)
            {
                var topicMeta = await dbContext.CatalogNodes
                    .AsNoTracking()
                    .Where(t => t.Id == parsedPos.Value.TopicId)
                    .Select(t => new { t.Id, t.Name, t.LearningTrack, t.ModuleName })
                    .FirstOrDefaultAsync(cancellationToken);

                if (topicMeta is not null)
                {
                    var activeLessonForCont = await dbContext.Lessons
                        .AsNoTracking()
                        .Where(l => l.TopicId == topicMeta.Id && l.Status == LessonStatuses.Published && l.IsActivePublished)
                        .Select(l => new { l.Revision, l.SchemaVersion, l.DocumentJson })
                        .FirstOrDefaultAsync(cancellationToken);

                    var contIsUniversal = activeLessonForCont is not null
                                          && LearningService.IsUniversalSchema(activeLessonForCont.SchemaVersion);
                    var contDifficulty = contIsUniversal ? string.Empty : parsedPos.Value.Difficulty;
                    var contCompleted = 0;
                    var contTotal = 0;
                    var contPct = 0;

                    if (activeLessonForCont is not null)
                    {
                        var secQuery = dbContext.UserSectionProgress
                            .AsNoTracking()
                            .Where(s => s.UserId == userId.Value
                                        && s.TopicId == topicMeta.Id
                                        && s.DifficultyLevel == contDifficulty
                                        && s.IsCompleted);
                        if (!contIsUniversal)
                        {
                            secQuery = secQuery.Where(s => s.LessonRevision == activeLessonForCont.Revision);
                        }
                        var doneIds = await secQuery.Select(s => s.SectionId).Distinct().ToListAsync(cancellationToken);
                        (contCompleted, contTotal, contPct) = LearningService.ComputeSectionProgress(
                            activeLessonForCont.DocumentJson,
                            contIsUniversal,
                            contDifficulty,
                            doneIds);
                    }

                    continueLearning = new ContinueLearningDto(
                        topicMeta.Id,
                        topicMeta.Name,
                        contDifficulty,
                        parsedPos.Value.SectionId,
                        topicMeta.LearningTrack,
                        topicMeta.ModuleName,
                        CompletedSections: contCompleted,
                        TotalSections: contTotal,
                        ProgressPercent: contPct,
                        IsUniversal: contIsUniversal,
                        IsMastered: masteredSet.Contains(topicMeta.Id));
                }
            }

            await LearningService.EnsureCatalogRoadmapsAsync(dbContext, cancellationToken);
            var activeRoadmaps = await BuildRoadmapSummariesAsync(dbContext, userId.Value, enrolledOnly: true, cancellationToken);
            var allRevisions = await BuildRevisionItemsAsync(dbContext, userId.Value, cancellationToken);
            var pendingRevisions = allRevisions.Where(r => r.Status is "overdue" or "due").ToList();

            var recentActivity = meaningfulActivities
                .Take(8)
                .Select(a => new RecentActivityItemDto(
                    a.Id,
                    a.ActivityType,
                    FormatActivityLabel(a.ActivityType),
                    a.OccurredAtUtc))
                .ToList();

            var achievements = LearningService.ComputeAchievements(
                completedLevelsCount, masteredSet.Count, currentStreak, longestStreak);

            return Results.Ok(new DashboardSummaryDto(
                TotalXp: totalXp,
                Level: level,
                CurrentLevelXp: currentLevelXp,
                NextLevelXp: nextLevelXp,
                LevelProgressPercent: levelPct,
                CurrentStreak: currentStreak,
                LongestStreak: longestStreak,
                TopicsMastered: masteredSet.Count,
                TotalPublishedLessons: totalPublishedLessons,
                OverallProgressPercent: Math.Clamp(overallPct, 0, 100),
                PendingRevisionCount: pendingRevisions.Count,
                OverdueRevisionCount: allRevisions.Count(r => r.Status == "overdue"),
                ContinueLearning: continueLearning,
                WeeklyActivity: weekly,
                ActiveRoadmaps: activeRoadmaps,
                PendingRevisions: pendingRevisions.Take(5).ToList(),
                RecentActivity: recentActivity,
                Achievements: achievements,
                ActiveCategories: activeCategoriesCount,
                ActiveTopics: activeTopicsCount,
                TopicsInProgress: topicsInProgressCount));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetLearningDashboard");

        app.MapGet("/api/learning/achievements", async (
            DateOnly? localDate,
            int? tzOffsetMinutes,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var today = LearningService.ResolveUserLocalDate(localDate, tzOffsetMinutes);
            var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId.Value, cancellationToken);
            var completedLevels = await dbContext.UserTopicProgress
                .AsNoTracking()
                .CountAsync(p => p.UserId == userId.Value && p.Status == TopicProgressStatuses.Completed, cancellationToken);
            var dates = await dbContext.UserActivity
                .AsNoTracking()
                .Where(a => a.UserId == userId.Value && ActivityTypes.MeaningfulTypes.Contains(a.ActivityType))
                .Select(a => a.ActivityDate)
                .ToListAsync(cancellationToken);

            var (currentStreak, longestStreak) = LearningService.ComputeStreaks(dates, today);
            return Results.Ok(LearningService.ComputeAchievements(
                completedLevels, masteredSet.Count, currentStreak, longestStreak));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("GetAchievements");

        // =========================================================
        // 8. Topic Suggestions (Learner + Admin)
        // =========================================================

        app.MapGet("/api/learning/suggestions", async (
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var items = await (
                from s in dbContext.TopicSuggestions.AsNoTracking()
                join u in dbContext.UserProfiles.AsNoTracking() on s.UserId equals u.Id
                where s.UserId == userId.Value
                orderby s.CreatedAtUtc descending
                select new TopicSuggestionDto(
                    s.Id, s.UserId, u.DisplayName, s.Title, s.Description,
                    s.SuggestedTrack, s.Status, s.AdminNotes, s.ReviewedAtUtc,
                    s.CreatedAtUtc, s.UpdatedAtUtc)
            ).ToListAsync(cancellationToken);

            return Results.Ok(items);
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("ListMySuggestions");

        app.MapPost("/api/learning/suggestions", async (
            CreateSuggestionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var userId = httpContext.User.GetUserId();
            if (userId is null) return Results.Unauthorized();

            var title = request.Title?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["title"] = ["Topic title is required."]
                });
            }
            if (title.Length > 200)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["title"] = ["Topic title must be 200 characters or fewer."]
                });
            }

            var description = request.Description?.Trim() ?? string.Empty;
            if (description.Length > 2000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["description"] = ["Description must be 2,000 characters or fewer."]
                });
            }

            var track = string.IsNullOrWhiteSpace(request.SuggestedTrack) ? null : request.SuggestedTrack.Trim();
            if (track is not null && track.Length > 200) track = track[..200];

            var now = DateTimeOffset.UtcNow;
            var suggestion = new TopicSuggestion
            {
                Id = Guid.NewGuid(),
                UserId = userId.Value,
                Title = title,
                Description = description,
                SuggestedTrack = track,
                Status = SuggestionStatuses.Pending,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            dbContext.TopicSuggestions.Add(suggestion);
            await dbContext.SaveChangesAsync(cancellationToken);

            var userName = await dbContext.UserProfiles
                .AsNoTracking()
                .Where(u => u.Id == userId.Value)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken) ?? "Learner";

            return Results.Created($"/api/learning/suggestions/{suggestion.Id}", new TopicSuggestionDto(
                suggestion.Id, suggestion.UserId, userName, suggestion.Title, suggestion.Description,
                suggestion.SuggestedTrack, suggestion.Status, suggestion.AdminNotes, suggestion.ReviewedAtUtc,
                suggestion.CreatedAtUtc, suggestion.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AuthenticatedUser)
          .WithName("CreateTopicSuggestion");

        app.MapGet("/api/admin/suggestions", async (
            string? status,
            int? page,
            int? pageSize,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

            var query = dbContext.TopicSuggestions.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(status))
            {
                var st = status.Trim();
                query = query.Where(s => s.Status == st);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var items = await (
                from s in query
                join u in dbContext.UserProfiles.AsNoTracking() on s.UserId equals u.Id
                orderby s.CreatedAtUtc descending
                select new TopicSuggestionDto(
                    s.Id, s.UserId, u.DisplayName, s.Title, s.Description,
                    s.SuggestedTrack, s.Status, s.AdminNotes, s.ReviewedAtUtc,
                    s.CreatedAtUtc, s.UpdatedAtUtc)
            )
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

            return Results.Ok(new PagedResponse<TopicSuggestionDto>(items, totalCount, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListSuggestions");

        app.MapPatch("/api/admin/suggestions/{id:guid}", async (
            Guid id,
            ReviewSuggestionRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminId = httpContext.User.GetUserId();
            if (adminId is null) return Results.Unauthorized();

            var newStatus = request.Status?.Trim() ?? string.Empty;
            if (newStatus is not (SuggestionStatuses.Approved or SuggestionStatuses.Rejected or SuggestionStatuses.Pending or SuggestionStatuses.Implemented))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = ["Status must be Pending, Approved, Rejected, or Implemented."]
                });
            }

            var suggestion = await dbContext.TopicSuggestions
                .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (suggestion is null) return Results.NotFound();

            var notes = string.IsNullOrWhiteSpace(request.AdminNotes) ? null : request.AdminNotes.Trim();
            if (notes is not null && notes.Length > 1000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["adminNotes"] = ["Admin notes must be 1,000 characters or fewer."]
                });
            }

            // Approval does NOT generate content or modify the master catalog.
            var now = DateTimeOffset.UtcNow;
            suggestion.Status = newStatus;
            suggestion.AdminNotes = notes;
            suggestion.ReviewedByUserId = adminId.Value;
            suggestion.ReviewedAtUtc = now;
            suggestion.UpdatedAtUtc = now;

            await dbContext.SaveChangesAsync(cancellationToken);

            var userName = await dbContext.UserProfiles
                .AsNoTracking()
                .Where(u => u.Id == suggestion.UserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken) ?? "Learner";

            return Results.Ok(new TopicSuggestionDto(
                suggestion.Id, suggestion.UserId, userName, suggestion.Title, suggestion.Description,
                suggestion.SuggestedTrack, suggestion.Status, suggestion.AdminNotes, suggestion.ReviewedAtUtc,
                suggestion.CreatedAtUtc, suggestion.UpdatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminReviewSuggestion");

        return app;
    }

    private static async Task<List<RoadmapSummaryDto>> BuildRoadmapSummariesAsync(
        OverrideDbContext dbContext,
        Guid userId,
        bool enrolledOnly,
        CancellationToken cancellationToken)
    {
        var roadmaps = await dbContext.Roadmaps
            .AsNoTracking()
            .Where(r => r.IsPublished)
            .OrderBy(r => r.Description)
            .ThenBy(r => r.Title)
            .ToListAsync(cancellationToken);

        var enrollments = await dbContext.UserRoadmaps
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .ToDictionaryAsync(ur => ur.RoadmapId, ur => ur.EnrolledAtUtc, cancellationToken);

        if (enrolledOnly)
        {
            roadmaps = roadmaps.Where(r => enrollments.ContainsKey(r.Id)).ToList();
        }

        if (roadmaps.Count == 0)
        {
            return [];
        }

        var roadmapIds = roadmaps.Select(r => r.Id).ToList();
        var rtRows = await (
            from rt in dbContext.RoadmapTopics.AsNoTracking()
            join t in dbContext.CatalogNodes.AsNoTracking() on rt.TopicId equals t.Id
            where roadmapIds.Contains(rt.RoadmapId)
            orderby rt.SortOrder
            select new { rt.RoadmapId, rt.TopicId, t.Name, rt.SortOrder }
        ).ToListAsync(cancellationToken);

        var activeLessons = await dbContext.Lessons
            .AsNoTracking()
            .Where(l => l.Status == LessonStatuses.Published && l.IsActivePublished)
            .Select(l => l.TopicId)
            .ToListAsync(cancellationToken);
        var availableSet = activeLessons.ToHashSet(StringComparer.Ordinal);

        var masteredSet = await LearningService.GetMasteredTopicIdsAsync(dbContext, userId, cancellationToken);

        var grouped = rtRows.GroupBy(x => x.RoadmapId).ToDictionary(g => g.Key, g => g.ToList());

        return roadmaps.Select(r =>
        {
            var topics = grouped.GetValueOrDefault(r.Id) ?? [];
            var available = topics.Where(t => availableSet.Contains(t.TopicId)).ToList();
            var completedCount = available.Count(t => masteredSet.Contains(t.TopicId));
            var pct = available.Count > 0 ? (int)Math.Round(completedCount * 100.0 / available.Count) : 0;
            var next = available.FirstOrDefault(t => !masteredSet.Contains(t.TopicId));
            var isEnrolled = enrollments.TryGetValue(r.Id, out var enrolledAt);

            return new RoadmapSummaryDto(
                Id: r.Id,
                Slug: r.Slug,
                Title: r.Title,
                Description: r.Description,
                IsEnrolled: isEnrolled,
                EnrolledAtUtc: isEnrolled ? enrolledAt : null,
                TotalTopics: topics.Count,
                AvailableTopics: available.Count,
                CompletedTopics: completedCount,
                ProgressPercent: Math.Clamp(pct, 0, 100),
                NextTopicId: next?.TopicId,
                NextTopicTitle: next?.Name);
        }).ToList();
    }

    private static async Task<List<RevisionItemDto>> BuildRevisionItemsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var todayEnd = new DateTimeOffset(now.Year, now.Month, now.Day, 23, 59, 59, TimeSpan.Zero);

        var rows = await (
            from r in dbContext.RevisionSchedules.AsNoTracking()
            join t in dbContext.CatalogNodes.AsNoTracking() on r.TopicId equals t.Id
            where r.UserId == userId
            orderby r.DueAtUtc ascending
            select new
            {
                r.Id,
                r.TopicId,
                t.Name,
                r.DifficultyLevel,
                r.LessonRevision,
                r.DueAtUtc,
                r.IntervalDays,
                r.EaseFactor,
                r.RepetitionCount,
                r.Reason,
                r.LastReviewedAtUtc
            }
        ).ToListAsync(cancellationToken);

        return rows.Select(r =>
        {
            var status = r.DueAtUtc < now
                ? "overdue"
                : r.DueAtUtc <= todayEnd
                    ? "due"
                    : "upcoming";

            return new RevisionItemDto(
                r.Id, r.TopicId, r.Name, r.DifficultyLevel, r.LessonRevision,
                r.DueAtUtc, r.IntervalDays, r.EaseFactor, r.RepetitionCount,
                r.Reason, status, r.LastReviewedAtUtc);
        }).ToList();
    }

    private static string FormatActivityLabel(string activityType) => activityType switch
    {
        ActivityTypes.SectionCompleted => "Completed a lesson section",
        ActivityTypes.AssessmentPassed => "Passed a level assessment",
        ActivityTypes.AssessmentSubmitted => "Submitted a level assessment",
        ActivityTypes.TopicMastered => "Mastered a topic",
        ActivityTypes.RevisionCompleted => "Completed a spaced revision",
        _ => activityType
    };

    private static string? ResolveActiveSectionTitle(string documentJson, string? difficultyLevel, string sectionId) =>
        Override.Api.Lessons.LessonHierarchy.FindSection(documentJson, difficultyLevel, sectionId).Title;

    private static int CountLevelSections(string documentJson, string difficultyLevel) =>
        Override.Api.Lessons.LessonHierarchy.CountLevelSections(documentJson, difficultyLevel);
}
