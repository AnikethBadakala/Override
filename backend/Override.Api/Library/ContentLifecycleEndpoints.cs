using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Auth;
using Override.Api.Data;
using Override.Api.Search;

namespace Override.Api.Library;

public static class ContentLifecycleEndpoints
{
    public static IEndpointRouteBuilder MapContentLifecycleEndpoints(this IEndpointRouteBuilder app)
    {
        // =========================================================
        // Dependency Inspection (Before Destructive Actions)
        // =========================================================

        app.MapGet("/api/admin/topics/{id}/dependencies", async (
            string id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            var deps = await ComputeTopicDependenciesAsync(dbContext, topic, cancellationToken);
            return Results.Ok(deps);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetTopicDependencies");

        app.MapGet("/api/admin/lessons/{id:guid}/dependencies", async (
            Guid id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var lesson = await dbContext.Lessons
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
            if (lesson is null) return Results.NotFound();

            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == lesson.TopicId, cancellationToken);

            var deps = await ComputeLessonDependenciesAsync(dbContext, lesson, topic?.Name ?? lesson.Title, cancellationToken);
            return Results.Ok(deps);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetLessonDependencies");

        // =========================================================
        // Unpublish Lesson (Reversible; Preserves History)
        // =========================================================

        app.MapPost("/api/admin/lessons/{id:guid}/unpublish", async (
            Guid id,
            LifecycleReasonRequest? request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var isRelational = dbContext.Database.IsRelational();
            await using var transaction = isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            try
            {
                var lesson = await dbContext.Lessons
                    .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
                if (lesson is null) return Results.NotFound();

                var wasActive = lesson.IsActivePublished;
                var wasPublished = string.Equals(lesson.Status, LessonStatuses.Published, StringComparison.Ordinal);

                lesson.Status = LessonStatuses.Draft;
                lesson.IsActivePublished = false;
                lesson.UpdatedAtUtc = DateTimeOffset.UtcNow;

                await SearchService.RemoveTopicEntriesAsync(dbContext, lesson.TopicId, cancellationToken, saveChanges: false);

                AddAuditLog(
                    dbContext,
                    adminUserId.Value,
                    action: "UnpublishLesson",
                    targetType: "Lesson",
                    targetId: lesson.Id.ToString(),
                    targetTitle: lesson.Title,
                    revision: lesson.Revision,
                    result: "Succeeded",
                    reason: request?.Reason,
                    metadata: new { topicId = lesson.TopicId, wasActivePublished = wasActive, wasPublished });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                // If another published revision somehow existed (defensive), re-sync; otherwise stays unpublished.
                return Results.Ok(new
                {
                    id = lesson.Id,
                    topicId = lesson.TopicId,
                    revision = lesson.Revision,
                    status = lesson.Status,
                    isActivePublished = lesson.IsActivePublished
                });
            }
            catch
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminUnpublishLesson");

        // =========================================================
        // Delete Draft or Unused Lesson Revision
        // =========================================================

        app.MapDelete("/api/admin/lessons/{id:guid}", async (
            Guid id,
            string? reason,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var lesson = await dbContext.Lessons
                .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
            if (lesson is null) return Results.NotFound();

            if (lesson.IsActivePublished && string.Equals(lesson.Status, LessonStatuses.Published, StringComparison.Ordinal))
            {
                AddAuditLog(
                    dbContext, adminUserId.Value, "DeleteRevision", "Lesson", lesson.Id.ToString(),
                    lesson.Title, lesson.Revision, "Blocked", reason,
                    new { topicId = lesson.TopicId, blocker = "ActivePublished" });
                await dbContext.SaveChangesAsync(cancellationToken);

                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Cannot delete the currently active published revision. Unpublish it first to preserve learner access integrity.");
            }

            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == lesson.TopicId, cancellationToken);

            var deps = await ComputeLessonDependenciesAsync(dbContext, lesson, topic?.Name ?? lesson.Title, cancellationToken);
            if (!deps.CanPermanentDelete)
            {
                AddAuditLog(
                    dbContext, adminUserId.Value,
                    string.Equals(lesson.Status, LessonStatuses.Draft, StringComparison.Ordinal) ? "DeleteDraft" : "DeleteRevision",
                    "Lesson", lesson.Id.ToString(), lesson.Title, lesson.Revision, "Blocked", reason,
                    new { topicId = lesson.TopicId, deps.Blockers });
                await dbContext.SaveChangesAsync(cancellationToken);

                return Results.Json(new
                {
                    title = "Permanent deletion is blocked because protected historical learning records reference this revision.",
                    dependencies = deps
                }, statusCode: StatusCodes.Status409Conflict);
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var transaction = isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            try
            {
                // Detach any lesson assets safely (keep files intact)
                var assets = await dbContext.LessonAssets
                    .Where(a => a.LessonId == lesson.Id)
                    .ToListAsync(cancellationToken);
                foreach (var asset in assets)
                {
                    asset.LessonId = null;
                }

                // Remove any search entries specifically referencing this lesson ID
                var searchEntries = await dbContext.LessonSearchEntries
                    .Where(e => e.LessonId == lesson.Id)
                    .ToListAsync(cancellationToken);
                if (searchEntries.Count > 0)
                {
                    dbContext.LessonSearchEntries.RemoveRange(searchEntries);
                }

                var actionName = string.Equals(lesson.Status, LessonStatuses.Draft, StringComparison.Ordinal)
                    ? "DeleteDraft"
                    : "DeleteRevision";

                dbContext.Lessons.Remove(lesson);

                AddAuditLog(
                    dbContext, adminUserId.Value, actionName, "Lesson", lesson.Id.ToString(),
                    lesson.Title, lesson.Revision, "Succeeded", reason,
                    new { topicId = lesson.TopicId, revision = lesson.Revision });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return Results.NoContent();
            }
            catch
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteLesson");

        // =========================================================
        // Restore Archived Topic
        // =========================================================

        app.MapPost("/api/admin/topics/{id}/restore", async (
            string id,
            LifecycleReasonRequest? request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var topic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            topic.IsArchived = false;
            topic.IsActiveLibrary = true;
            topic.UpdatedAtUtc = DateTimeOffset.UtcNow;

            AddAuditLog(
                dbContext, adminUserId.Value, "RestoreTopic", "Topic", topic.Id,
                topic.Name, null, "Succeeded", request?.Reason, null);

            await dbContext.SaveChangesAsync(cancellationToken);
            await SearchService.SyncTopicAsync(dbContext, topic.Id, cancellationToken, saveChanges: true);

            return Results.Ok(new { topic.Id, topic.IsArchived, topic.IsActiveLibrary });
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRestoreTopic");

        // =========================================================
        // Permanent Independent Topic Deletion (Strict Safeguards)
        // =========================================================

        app.MapDelete("/api/admin/topics/{id}", async (
            string id,
            string? confirmTitle,
            string? reason,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var topic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            // Require explicit confirmation typing the topic title
            if (string.IsNullOrWhiteSpace(confirmTitle)
                || !string.Equals(confirmTitle.Trim(), topic.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Confirmation title does not match the topic title. Type the exact topic title to confirm permanent deletion.");
            }

            var deps = await ComputeTopicDependenciesAsync(dbContext, topic, cancellationToken);
            if (!deps.CanPermanentDelete)
            {
                AddAuditLog(
                    dbContext, adminUserId.Value, "DeleteTopicPermanent", "Topic", topic.Id,
                    topic.Name, null, "Blocked", reason,
                    new { deps.AffectedLearners, deps.Blockers });
                await dbContext.SaveChangesAsync(cancellationToken);

                return Results.Json(new
                {
                    title = "Permanent deletion is unavailable because protected historical records or dependencies exist. Archive or unpublish this topic instead.",
                    dependencies = deps
                }, statusCode: StatusCodes.Status409Conflict);
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var transaction = isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            try
            {
                await SearchService.RemoveTopicEntriesAsync(dbContext, topic.Id, cancellationToken, saveChanges: false);

                var lessons = await dbContext.Lessons
                    .Where(l => l.TopicId == topic.Id)
                    .ToListAsync(cancellationToken);

                var lessonIds = lessons.Select(l => l.Id).ToList();
                if (lessonIds.Count > 0)
                {
                    var assets = await dbContext.LessonAssets
                        .Where(a => a.LessonId != null && lessonIds.Contains(a.LessonId.Value))
                        .ToListAsync(cancellationToken);
                    foreach (var asset in assets)
                    {
                        asset.LessonId = null;
                    }
                }

                dbContext.Lessons.RemoveRange(lessons);

                var prereqs = await dbContext.CatalogPrerequisites
                    .Where(p => p.NodeId == topic.Id || p.PrerequisiteNodeId == topic.Id)
                    .ToListAsync(cancellationToken);
                if (prereqs.Count > 0)
                {
                    dbContext.CatalogPrerequisites.RemoveRange(prereqs);
                }

                var topicTitle = topic.Name;
                var topicId = topic.Id;
                dbContext.CatalogNodes.Remove(topic);

                AddAuditLog(
                    dbContext, adminUserId.Value, "DeleteTopicPermanent", "Topic", topicId,
                    topicTitle, null, "Succeeded", reason,
                    new { deletedRevisions = lessons.Count });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return Results.NoContent();
            }
            catch
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteTopicPermanent");

        // =========================================================
        // Safe Delete Topic Content (Preserves ALL Learner History)
        // =========================================================

        app.MapGet("/api/admin/topics/{id}/delete-content-impact", async (
            string id,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var topic = await dbContext.CatalogNodes
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            var deps = await ComputeTopicDependenciesAsync(dbContext, topic, cancellationToken);
            var assetCount = await dbContext.LessonAssets
                .AsNoTracking()
                .CountAsync(a => a.LessonId != null && dbContext.Lessons.Any(l => l.Id == a.LessonId && l.TopicId == id), cancellationToken);
            var searchEntryCount = await dbContext.LessonSearchEntries
                .AsNoTracking()
                .CountAsync(e => e.TopicId == id, cancellationToken);

            var willRemove = new List<string>
            {
                $"{deps.LessonRevisionCount} content revision(s) (learning sections, code examples, diagrams, assessments, and JSON payloads)",
                $"{searchEntryCount} search index entry/entries"
            };
            if (assetCount > 0)
            {
                willRemove.Add($"{assetCount} lesson asset reference(s) (unreferenced links detached safely)");
            }

            var willPreserve = new List<string>
            {
                $"Stable topic identity ('{topic.Name}', ID: {topic.Id})",
                $"{deps.TopicProgressCount} learner topic progress record(s)",
                $"{deps.SectionProgressCount} historical section completion record(s)",
                $"{deps.AssessmentAttemptCount} assessment attempt(s) and recorded scores (lesson title snapshotted)",
                $"{deps.EngagementRecordCount} time-spent / engagement history record(s)",
                $"{deps.XpTransactionCount} XP transaction(s) and achievements",
                $"{deps.ActivityRecordCount} historical learning activity record(s)",
                $"{deps.BookmarkCount} bookmark(s) (will display an unavailable state)",
                $"{deps.PersonalNoteCount} personal note(s)",
                $"{deps.RoadmapLinkCount} roadmap relationship(s)",
                "Administrative audit history"
            };

            return Results.Ok(new DeleteContentImpactDto(
                TopicId: topic.Id,
                Title: topic.Name,
                IsAlreadyDeleted: topic.IsContentDeleted,
                AffectedLearners: deps.AffectedLearners,
                LessonRevisionCount: deps.LessonRevisionCount,
                SearchEntryCount: searchEntryCount,
                AssetReferenceCount: assetCount,
                WillRemove: willRemove,
                WillPreserve: willPreserve));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminGetTopicDeleteContentImpact");

        app.MapPost("/api/admin/topics/{id}/delete-content", async (
            string id,
            DeleteTopicContentRequest request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var topic = await dbContext.CatalogNodes
                .FirstOrDefaultAsync(n => n.Id == id && n.NodeType == CatalogNodeTypes.Topic, cancellationToken);
            if (topic is null) return Results.NotFound();

            if (string.IsNullOrWhiteSpace(request.ConfirmTitle)
                || !string.Equals(request.ConfirmTitle.Trim(), topic.Name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Confirmation title does not match the topic title. Type the exact topic title to confirm content deletion.");
            }

            if (string.IsNullOrWhiteSpace(request.Reason))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "An administrative reason is required before deleting topic content.");
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var transaction = isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            try
            {
                var lessons = await dbContext.Lessons
                    .Where(l => l.TopicId == topic.Id)
                    .ToListAsync(cancellationToken);

                var lessonIds = lessons.Select(l => l.Id).ToList();
                var lessonTitleMap = lessons.ToDictionary(l => l.Id, l => l.Title);

                // Snapshot historical lesson title & detach LessonId on assessment attempts (never cascade-delete attempts!)
                var attemptsUpdated = 0;
                if (lessonIds.Count > 0)
                {
                    var attempts = await dbContext.AssessmentAttempts
                        .Where(a => a.LessonId != null && lessonIds.Contains(a.LessonId.Value))
                        .ToListAsync(cancellationToken);

                    foreach (var attempt in attempts)
                    {
                        if (attempt.LessonId.HasValue && string.IsNullOrEmpty(attempt.HistoricalLessonTitle))
                        {
                            attempt.HistoricalLessonTitle = lessonTitleMap.GetValueOrDefault(attempt.LessonId.Value, topic.Name);
                        }
                        attempt.LessonId = null;
                        attemptsUpdated++;
                    }

                    // Detach lesson assets safely
                    var assets = await dbContext.LessonAssets
                        .Where(a => a.LessonId != null && lessonIds.Contains(a.LessonId.Value))
                        .ToListAsync(cancellationToken);
                    foreach (var asset in assets)
                    {
                        asset.LessonId = null;
                    }
                }

                // Remove search index entries for this topic
                await SearchService.RemoveTopicEntriesAsync(dbContext, topic.Id, cancellationToken, saveChanges: false);

                // Remove all authored lessons & revisions
                var deletedRevisionsCount = lessons.Count;
                if (lessons.Count > 0)
                {
                    dbContext.Lessons.RemoveRange(lessons);
                }

                // Mark stable topic identity as content-deleted (archived, hidden from learners, preserved for history)
                var now = DateTimeOffset.UtcNow;
                topic.IsContentDeleted = true;
                topic.ContentDeletedAtUtc = now;
                topic.IsArchived = true;
                topic.IsActiveLibrary = false;
                topic.UpdatedAtUtc = now;

                AddAuditLog(
                    dbContext,
                    adminUserId.Value,
                    action: "DeleteTopicContent",
                    targetType: "Topic",
                    targetId: topic.Id,
                    targetTitle: topic.Name,
                    revision: null,
                    result: "Succeeded",
                    reason: request.Reason,
                    metadata: new
                    {
                        deletedRevisions = deletedRevisionsCount,
                        snapshottedAssessmentAttempts = attemptsUpdated
                    });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return Results.Ok(new
                {
                    topicId = topic.Id,
                    title = topic.Name,
                    isContentDeleted = true,
                    contentDeletedAtUtc = now,
                    deletedRevisions = deletedRevisionsCount,
                    preservedAssessmentAttempts = attemptsUpdated
                });
            }
            catch
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminDeleteTopicContent");

        // =========================================================
        // Restore Previous Lesson Revision (Immutable History)
        // =========================================================

        app.MapPost("/api/admin/lessons/{id:guid}/restore", async (
            Guid id,
            LifecycleReasonRequest? request,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var sourceLesson = await dbContext.Lessons
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
            if (sourceLesson is null) return Results.NotFound();

            if (sourceLesson.PayloadPurged)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Cannot restore this superseded revision because its educational payload was removed; only metadata is retained.");
            }

            var isRelational = dbContext.Database.IsRelational();
            await using var transaction = isRelational
                ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
                : null;

            try
            {
                var maxRev = await dbContext.Lessons
                    .AsNoTracking()
                    .Where(l => l.TopicId == sourceLesson.TopicId)
                    .Select(l => (int?)l.Revision)
                    .MaxAsync(cancellationToken) ?? 0;

                var now = DateTimeOffset.UtcNow;
                var restored = new Lesson
                {
                    Id = Guid.NewGuid(),
                    TopicId = sourceLesson.TopicId,
                    Revision = maxRev + 1,
                    Title = sourceLesson.Title,
                    SchemaVersion = sourceLesson.SchemaVersion,
                    Status = LessonStatuses.Draft,
                    IsActivePublished = false,
                    DocumentJson = sourceLesson.DocumentJson,
                    ContentHash = sourceLesson.ContentHash,
                    CreatedAtUtc = now,
                    UpdatedAtUtc = now
                };

                dbContext.Lessons.Add(restored);

                AddAuditLog(
                    dbContext,
                    adminUserId.Value,
                    action: "RestoreLessonRevision",
                    targetType: "Lesson",
                    targetId: restored.Id.ToString(),
                    targetTitle: restored.Title,
                    revision: restored.Revision,
                    result: "Succeeded",
                    reason: request?.Reason ?? $"Restored from Revision {sourceLesson.Revision}",
                    metadata: new { topicId = sourceLesson.TopicId, sourceLessonId = sourceLesson.Id, sourceRevision = sourceLesson.Revision, newRevision = restored.Revision });

                await dbContext.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return Results.Ok(new
                {
                    id = restored.Id,
                    topicId = restored.TopicId,
                    revision = restored.Revision,
                    restoredFromRevision = sourceLesson.Revision,
                    status = restored.Status,
                    title = restored.Title
                });
            }
            catch
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminRestoreLessonRevision");

        // =========================================================
        // Safe Superseded Knowledge Library Payload Cleanup (Idempotent)
        // =========================================================

        app.MapPost("/api/admin/lessons/purge-superseded", async (
            string? topicId,
            HttpContext httpContext,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var adminUserId = httpContext.User.GetUserId();
            if (adminUserId is null) return Results.Unauthorized();

            var result = await Override.Api.Lessons.LessonService.PurgeSupersededPayloadsAsync(
                dbContext, topicId, cancellationToken);

            AddAuditLog(
                dbContext,
                adminUserId.Value,
                action: "PurgeSupersededLessonPayloads",
                targetType: "Lesson",
                targetId: string.IsNullOrWhiteSpace(topicId) ? "all" : topicId.Trim(),
                targetTitle: "Knowledge Library superseded payload cleanup",
                revision: null,
                result: "Succeeded",
                reason: "Metadata-only retention policy",
                metadata: result);

            await dbContext.SaveChangesAsync(cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminPurgeSupersededLessonPayloads");

        // =========================================================
        // Administrative Audit Log Query
        // =========================================================

        app.MapGet("/api/admin/audit-logs", async (
            string? targetType,
            string? action,
            int? page,
            int? pageSize,
            OverrideDbContext dbContext,
            CancellationToken cancellationToken) =>
        {
            var safePage = Math.Max(1, page ?? 1);
            var safePageSize = Math.Clamp(pageSize ?? 25, 1, 100);

            var query = dbContext.AdminAuditLogs.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(targetType))
            {
                var tt = targetType.Trim();
                query = query.Where(a => a.TargetType == tt);
            }
            if (!string.IsNullOrWhiteSpace(action))
            {
                var act = action.Trim();
                query = query.Where(a => a.Action == act);
            }

            var totalCount = await query.CountAsync(cancellationToken);

            var items = await (
                from a in query
                join u in dbContext.UserProfiles.AsNoTracking() on a.AdminUserId equals u.Id into uGroup
                from admin in uGroup.DefaultIfEmpty()
                orderby a.CreatedAtUtc descending
                select new AdminAuditLogDto(
                    a.Id,
                    a.AdminUserId,
                    admin != null ? admin.DisplayName : "Unknown Admin",
                    a.Action,
                    a.TargetType,
                    a.TargetId,
                    a.TargetTitle,
                    a.Revision,
                    a.Result,
                    a.Reason,
                    a.MetadataJson,
                    a.CreatedAtUtc)
            )
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

            return Results.Ok(new PagedResponse<AdminAuditLogDto>(items, totalCount, safePage, safePageSize));
        }).RequireAuthorization(AuthPolicies.AdminOnly)
          .WithName("AdminListAuditLogs");

        return app;
    }

    public static void AddAuditLog(
        OverrideDbContext dbContext,
        Guid adminUserId,
        string action,
        string targetType,
        string targetId,
        string? targetTitle,
        int? revision,
        string result,
        string? reason,
        object? metadata)
    {
        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is not null && trimmedReason.Length > 1000)
        {
            trimmedReason = trimmedReason[..1000];
        }

        dbContext.AdminAuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminUserId = adminUserId,
            Action = action.Length > 64 ? action[..64] : action,
            TargetType = targetType.Length > 32 ? targetType[..32] : targetType,
            TargetId = targetId.Length > 120 ? targetId[..120] : targetId,
            TargetTitle = targetTitle is not null && targetTitle.Length > 500 ? targetTitle[..500] : targetTitle,
            Revision = revision,
            Result = result,
            Reason = trimmedReason,
            MetadataJson = metadata is null ? null : JsonSerializer.Serialize(metadata),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }

    private static async Task<ContentDependencySummaryDto> ComputeTopicDependenciesAsync(
        OverrideDbContext dbContext,
        CatalogNode topic,
        CancellationToken cancellationToken)
    {
        var topicId = topic.Id;

        var progressUsers = await dbContext.UserTopicProgress.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var sectionUsers = await dbContext.UserSectionProgress.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var attemptUsers = await dbContext.AssessmentAttempts.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var bookmarkUsers = await dbContext.Bookmarks.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var noteUsers = await dbContext.PersonalNotes.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var revisionUsers = await dbContext.RevisionSchedules.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);
        var engagementUsers = await dbContext.LearningEngagementDaily.AsNoTracking()
            .Where(x => x.TopicId == topicId).Select(x => x.UserId).ToListAsync(cancellationToken);

        var roadmapLinks = await dbContext.RoadmapTopics.AsNoTracking()
            .CountAsync(x => x.TopicId == topicId, cancellationToken);
        var childNodes = await dbContext.CatalogNodes.AsNoTracking()
            .CountAsync(x => x.ParentId == topicId, cancellationToken);
        var lessonRevisions = await dbContext.Lessons.AsNoTracking()
            .CountAsync(x => x.TopicId == topicId, cancellationToken);
        var activePublishedRev = await dbContext.Lessons.AsNoTracking()
            .Where(x => x.TopicId == topicId && x.Status == LessonStatuses.Published && x.IsActivePublished)
            .Select(x => (int?)x.Revision)
            .FirstOrDefaultAsync(cancellationToken);

        var xpCount = await dbContext.UserXpTransactions.AsNoTracking()
            .CountAsync(x => x.ReferenceId != null && x.ReferenceId.StartsWith(topicId), cancellationToken);
        var activityCount = await dbContext.UserActivity.AsNoTracking()
            .CountAsync(x => x.ReferenceId != null && x.ReferenceId.StartsWith(topicId), cancellationToken);

        var affectedLearners = progressUsers
            .Concat(sectionUsers)
            .Concat(attemptUsers)
            .Concat(bookmarkUsers)
            .Concat(noteUsers)
            .Concat(revisionUsers)
            .Concat(engagementUsers)
            .Distinct()
            .Count();

        var blockers = new List<string>();
        if (progressUsers.Count > 0) blockers.Add($"{progressUsers.Count} topic progress record(s)");
        if (sectionUsers.Count > 0) blockers.Add($"{sectionUsers.Count} section progress record(s)");
        if (attemptUsers.Count > 0) blockers.Add($"{attemptUsers.Count} assessment attempt(s)");
        if (bookmarkUsers.Count > 0) blockers.Add($"{bookmarkUsers.Count} bookmark(s)");
        if (noteUsers.Count > 0) blockers.Add($"{noteUsers.Count} personal note(s)");
        if (revisionUsers.Count > 0) blockers.Add($"{revisionUsers.Count} revision schedule(s)");
        if (roadmapLinks > 0) blockers.Add($"{roadmapLinks} roadmap relationship(s)");
        if (engagementUsers.Count > 0) blockers.Add($"{engagementUsers.Count} engagement tracking record(s)");
        if (xpCount > 0) blockers.Add($"{xpCount} XP transaction(s)");
        if (activityCount > 0) blockers.Add($"{activityCount} historical learning activity record(s)");
        if (childNodes > 0) blockers.Add($"{childNodes} child catalog node(s)");

        var status = topic.IsArchived
            ? "Archived"
            : activePublishedRev.HasValue
                ? "Published"
                : "Draft";

        return new ContentDependencySummaryDto(
            TargetType: "Topic",
            TargetId: topic.Id,
            Title: topic.Name,
            Revision: activePublishedRev,
            Status: status,
            AffectedLearners: affectedLearners,
            TopicProgressCount: progressUsers.Count,
            SectionProgressCount: sectionUsers.Count,
            AssessmentAttemptCount: attemptUsers.Count,
            BookmarkCount: bookmarkUsers.Count,
            PersonalNoteCount: noteUsers.Count,
            RevisionScheduleCount: revisionUsers.Count,
            RoadmapLinkCount: roadmapLinks,
            EngagementRecordCount: engagementUsers.Count,
            XpTransactionCount: xpCount,
            ActivityRecordCount: activityCount,
            LessonRevisionCount: lessonRevisions,
            CanPermanentDelete: blockers.Count == 0,
            Blockers: blockers);
    }

    private static async Task<ContentDependencySummaryDto> ComputeLessonDependenciesAsync(
        OverrideDbContext dbContext,
        Lesson lesson,
        string topicTitle,
        CancellationToken cancellationToken)
    {
        var attemptUsers = await dbContext.AssessmentAttempts.AsNoTracking()
            .Where(x => x.LessonId == lesson.Id).Select(x => x.UserId).ToListAsync(cancellationToken);
        var sectionUsers = await dbContext.UserSectionProgress.AsNoTracking()
            .Where(x => x.TopicId == lesson.TopicId && x.LessonRevision == lesson.Revision)
            .Select(x => x.UserId).ToListAsync(cancellationToken);
        var engagementUsers = await dbContext.LearningEngagementDaily.AsNoTracking()
            .Where(x => x.TopicId == lesson.TopicId && x.LessonRevision == lesson.Revision)
            .Select(x => x.UserId).ToListAsync(cancellationToken);
        var bookmarkCount = await dbContext.Bookmarks.AsNoTracking()
            .CountAsync(x => x.TopicId == lesson.TopicId && x.LessonRevision == lesson.Revision, cancellationToken);

        var blockers = new List<string>();
        if (lesson.IsActivePublished && string.Equals(lesson.Status, LessonStatuses.Published, StringComparison.Ordinal))
        {
            blockers.Add("Currently active published revision (unpublish first)");
        }
        if (attemptUsers.Count > 0) blockers.Add($"{attemptUsers.Count} assessment attempt(s)");
        if (sectionUsers.Count > 0) blockers.Add($"{sectionUsers.Count} section progress record(s) for Rev {lesson.Revision}");
        if (engagementUsers.Count > 0) blockers.Add($"{engagementUsers.Count} engagement record(s) for Rev {lesson.Revision}");

        var affectedLearners = attemptUsers.Concat(sectionUsers).Concat(engagementUsers).Distinct().Count();

        return new ContentDependencySummaryDto(
            TargetType: "Lesson",
            TargetId: lesson.Id.ToString(),
            Title: topicTitle,
            Revision: lesson.Revision,
            Status: lesson.IsActivePublished ? "Published (Active)" : lesson.Status,
            AffectedLearners: affectedLearners,
            TopicProgressCount: 0,
            SectionProgressCount: sectionUsers.Count,
            AssessmentAttemptCount: attemptUsers.Count,
            BookmarkCount: bookmarkCount,
            PersonalNoteCount: 0,
            RevisionScheduleCount: 0,
            RoadmapLinkCount: 0,
            EngagementRecordCount: engagementUsers.Count,
            XpTransactionCount: 0,
            ActivityRecordCount: 0,
            LessonRevisionCount: 1,
            CanPermanentDelete: blockers.Count == 0,
            Blockers: blockers);
    }
}

public sealed record LifecycleReasonRequest(string? Reason = null);

public sealed record DeleteTopicContentRequest(
    string ConfirmTitle,
    string Reason);

public sealed record DeleteContentImpactDto(
    string TopicId,
    string Title,
    bool IsAlreadyDeleted,
    int AffectedLearners,
    int LessonRevisionCount,
    int SearchEntryCount,
    int AssetReferenceCount,
    IReadOnlyList<string> WillRemove,
    IReadOnlyList<string> WillPreserve);

public sealed record ContentDependencySummaryDto(
    string TargetType,
    string TargetId,
    string Title,
    int? Revision,
    string Status,
    int AffectedLearners,
    int TopicProgressCount,
    int SectionProgressCount,
    int AssessmentAttemptCount,
    int BookmarkCount,
    int PersonalNoteCount,
    int RevisionScheduleCount,
    int RoadmapLinkCount,
    int EngagementRecordCount,
    int XpTransactionCount,
    int ActivityRecordCount,
    int LessonRevisionCount,
    bool CanPermanentDelete,
    IReadOnlyList<string> Blockers);

public sealed record AdminAuditLogDto(
    Guid Id,
    Guid? AdminUserId,
    string AdminDisplayName,
    string Action,
    string TargetType,
    string TargetId,
    string? TargetTitle,
    int? Revision,
    string Result,
    string? Reason,
    string? MetadataJson,
    DateTimeOffset CreatedAtUtc);
