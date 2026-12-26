using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Override.Api.Data;

namespace Override.Api.Admin;

public sealed record UserDataImpactCounts(
    int TopicProgress,
    int SectionProgress,
    int LessonAssessmentAttempts,
    int RevisionSchedules,
    int Bookmarks,
    int ProjectBookmarks,
    int PersonalNotes,
    int TopicSuggestions,
    int UserActivity,
    int XpTransactions,
    int EngagementDaily,
    int HeartbeatStates,
    int RoadmapEnrollments,
    int ProjectEnrollments,
    int ProjectTaskProgress,
    int IndependentAssessments,
    int IndependentAssessmentAttempts,
    int ActiveSessions,
    int TotalRecords);

public sealed record SharedReferenceCounts(
    int PublishedLessons,
    int PublishedProjectRevisions,
    int UploadedProjectPackages,
    int ImportHistoryRecords,
    int ReviewedSuggestions,
    int AuditLogsAuthored);

public sealed record UserDataImpactPreviewResponse(
    Guid UserId,
    string DisplayName,
    string Role,
    bool IsActive,
    string Operation,
    bool CanProceed,
    string? BlockReason,
    UserDataImpactCounts WillDelete,
    SharedReferenceCounts SharedReferencesPreserved,
    string[] PreservedItems,
    string[] DeletedCategories);

public sealed record DestructiveUserActionRequest(
    string? ConfirmDisplayName,
    string? Reason);

public sealed record DestructiveUserActionResult(
    bool Succeeded,
    int StatusCode,
    string? ErrorTitle,
    string? ErrorCode,
    string Operation,
    Guid TargetUserId,
    UserDataImpactCounts DeletedCounts,
    SharedReferenceCounts DetachedSharedReferences,
    int RevokedSessions,
    DateTimeOffset ExecutedAtUtc);

public static class UserDataManagementService
{
    public const string OperationReset = "reset_learning_data";
    public const string OperationHardDelete = "permanent_delete_user";

    private static readonly string[] ResetPreservedItems =
    [
        "User account and identity",
        "Access ID and authentication credentials",
        "Display name, role, and account status",
        "Account creation date and login sessions",
        "All shared Knowledge Library topics and AI Project Lab content",
        "Other learners' progress and records"
    ];

    private static readonly string[] ResetDeletedCategories =
    [
        "Knowledge Library topic & difficulty progress",
        "Chapter, concept & section completions",
        "Lesson assessment attempts, scores & answers",
        "Spaced repetition & revision schedules",
        "Topic, section & AI Project Lab bookmarks",
        "Personal notes & topic suggestions",
        "XP transactions, levels, achievements & streaks",
        "Daily learning engagement & heartbeat resume state",
        "Roadmap enrollments",
        "AI Project Lab enrollments, milestone & task progress",
        "Private uploaded independent assessments & attempt history"
    ];

    private static readonly string[] HardDeletePreservedItems =
    [
        "Shared Knowledge Library topics, lessons & revisions (author reference detached)",
        "Shared AI Project Lab projects & packages (author reference detached)",
        "Shared import history & audit trail (user reference anonymized)",
        "All other learners' accounts and records"
    ];

    private static readonly string[] HardDeleteDeletedCategories =
    [
        "User account, Access ID hash & profile",
        "All active & historical login sessions (immediate revocation)",
        "All learning progress, bookmarks, notes & suggestions",
        "All XP, streaks, activity & engagement records",
        "All lesson assessment attempts & revision schedules",
        "All roadmap enrollments & AI Project Lab progress",
        "All private uploaded independent assessments & attempt history"
    ];

    public static async Task<(bool CanProceed, string? BlockReason)> CheckEligibilityAsync(
        OverrideDbContext dbContext,
        UserProfile target,
        Guid actingAdminId,
        string operation,
        CancellationToken cancellationToken)
    {
        if (operation == OperationHardDelete)
        {
            if (target.Id == actingAdminId)
            {
                return (false, "You cannot permanently delete your own administrator account.");
            }

            if (target.Role == AppRoles.Admin && target.IsActive)
            {
                var otherActiveAdmins = await dbContext.UserProfiles
                    .AsNoTracking()
                    .CountAsync(
                        u => u.Role == AppRoles.Admin && u.IsActive && u.Id != target.Id,
                        cancellationToken);

                if (otherActiveAdmins == 0)
                {
                    return (false, "Cannot permanently delete the last active administrator account.");
                }
            }
        }

        return (true, null);
    }

    public static async Task<UserDataImpactPreviewResponse?> BuildPreviewAsync(
        OverrideDbContext dbContext,
        Guid targetUserId,
        Guid actingAdminId,
        string operation,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.UserProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var (canProceed, blockReason) = await CheckEligibilityAsync(
            dbContext, user, actingAdminId, operation, cancellationToken);

        var counts = await GatherCountsAsync(dbContext, targetUserId, includeSessions: operation == OperationHardDelete, cancellationToken);
        var sharedRefs = await GatherSharedReferencesAsync(dbContext, targetUserId, cancellationToken);

        return new UserDataImpactPreviewResponse(
            UserId: user.Id,
            DisplayName: user.DisplayName,
            Role: user.Role,
            IsActive: user.IsActive,
            Operation: operation,
            CanProceed: canProceed,
            BlockReason: blockReason,
            WillDelete: counts,
            SharedReferencesPreserved: sharedRefs,
            PreservedItems: operation == OperationReset ? ResetPreservedItems : HardDeletePreservedItems,
            DeletedCategories: operation == OperationReset ? ResetDeletedCategories : HardDeleteDeletedCategories);
    }

    public static async Task<DestructiveUserActionResult> ResetLearningDataAsync(
        OverrideDbContext dbContext,
        Guid targetUserId,
        Guid actingAdminId,
        DestructiveUserActionRequest request,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.UserProfiles
            .FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken);

        if (user is null)
        {
            return Fail(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "User account not found.", OperationReset, targetUserId);
        }

        var validationError = ValidateRequest(request, user.DisplayName);
        if (validationError is not null)
        {
            return Fail(StatusCodes.Status400BadRequest, "VALIDATION_FAILED", validationError, OperationReset, targetUserId);
        }

        var sanitizedReason = SanitizeReason(request.Reason!);
        var executedAt = DateTimeOffset.UtcNow;

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var counts = await GatherCountsAsync(dbContext, targetUserId, includeSessions: false, cancellationToken);
            await DeletePersonalLearningRecordsAsync(dbContext, targetUserId, cancellationToken);

            // Audit log stores minimal non-sensitive metadata (no deleted personal content)
            dbContext.AdminAuditLogs.Add(new AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminUserId = actingAdminId,
                Action = "UserLearningDataReset",
                TargetType = "User",
                TargetId = targetUserId.ToString(),
                TargetTitle = user.DisplayName,
                Result = "Succeeded",
                Reason = sanitizedReason,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    operation = OperationReset,
                    totalDeletedRecords = counts.TotalRecords,
                    topicProgress = counts.TopicProgress,
                    sectionProgress = counts.SectionProgress,
                    lessonAssessmentAttempts = counts.LessonAssessmentAttempts,
                    bookmarks = counts.Bookmarks + counts.ProjectBookmarks,
                    notes = counts.PersonalNotes,
                    xpTransactions = counts.XpTransactions,
                    independentAssessments = counts.IndependentAssessments,
                    independentAssessmentAttempts = counts.IndependentAssessmentAttempts,
                    projectEnrollments = counts.ProjectEnrollments,
                    projectTaskProgress = counts.ProjectTaskProgress
                }),
                CreatedAtUtc = executedAt
            });

            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new DestructiveUserActionResult(
                Succeeded: true,
                StatusCode: StatusCodes.Status200OK,
                ErrorTitle: null,
                ErrorCode: null,
                Operation: OperationReset,
                TargetUserId: targetUserId,
                DeletedCounts: counts,
                DetachedSharedReferences: new SharedReferenceCounts(0, 0, 0, 0, 0, 0),
                RevokedSessions: 0,
                ExecutedAtUtc: executedAt);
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

    public static async Task<DestructiveUserActionResult> PermanentlyDeleteUserAsync(
        OverrideDbContext dbContext,
        Guid targetUserId,
        Guid actingAdminId,
        DestructiveUserActionRequest request,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.UserProfiles
            .FirstOrDefaultAsync(u => u.Id == targetUserId, cancellationToken);

        if (user is null)
        {
            return Fail(StatusCodes.Status404NotFound, "USER_NOT_FOUND", "User account not found.", OperationHardDelete, targetUserId);
        }

        var (canProceed, blockReason) = await CheckEligibilityAsync(
            dbContext, user, actingAdminId, OperationHardDelete, cancellationToken);

        if (!canProceed)
        {
            return Fail(StatusCodes.Status409Conflict, "DELETE_BLOCKED", blockReason ?? "User cannot be deleted.", OperationHardDelete, targetUserId);
        }

        var validationError = ValidateRequest(request, user.DisplayName);
        if (validationError is not null)
        {
            return Fail(StatusCodes.Status400BadRequest, "VALIDATION_FAILED", validationError, OperationHardDelete, targetUserId);
        }

        var sanitizedReason = SanitizeReason(request.Reason!);
        var executedAt = DateTimeOffset.UtcNow;
        var targetIdStr = targetUserId.ToString();

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var counts = await GatherCountsAsync(dbContext, targetUserId, includeSessions: true, cancellationToken);
            var sharedRefs = await GatherSharedReferencesAsync(dbContext, targetUserId, cancellationToken);

            // 1. Delete all personal learning & independent assessment data
            await DeletePersonalLearningRecordsAsync(dbContext, targetUserId, cancellationToken);

            // 2. Delete all active & historical sessions immediately
            var sessions = await dbContext.UserSessions
                .Where(s => s.UserId == targetUserId)
                .ToListAsync(cancellationToken);
            var revokedSessionCount = sessions.Count;
            if (sessions.Count > 0)
            {
                dbContext.UserSessions.RemoveRange(sessions);
            }

            // 3. Safely detach/anonymize shared content & admin audit references
            var publishedLessons = await dbContext.Lessons
                .Where(l => l.PublishedByUserId == targetUserId)
                .ToListAsync(cancellationToken);
            foreach (var lesson in publishedLessons) lesson.PublishedByUserId = null;

            var projectRevisions = await dbContext.ProjectRevisions
                .Where(r => r.PublishedByUserId == targetUserId)
                .ToListAsync(cancellationToken);
            foreach (var rev in projectRevisions) rev.PublishedByUserId = null;

            var projectPackages = await dbContext.ProjectPackages
                .Where(p => p.UploadedByUserId == targetUserId)
                .ToListAsync(cancellationToken);
            foreach (var pkg in projectPackages) pkg.UploadedByUserId = null;

            var importRecords = await dbContext.ImportHistory
                .Where(i => i.ImportedByUserId == targetUserId)
                .ToListAsync(cancellationToken);
            foreach (var imp in importRecords) imp.ImportedByUserId = null;

            var reviewedSuggestions = await dbContext.TopicSuggestions
                .Where(s => s.ReviewedByUserId == targetUserId)
                .ToListAsync(cancellationToken);
            foreach (var sug in reviewedSuggestions) sug.ReviewedByUserId = null;

            var priorAuditLogs = await dbContext.AdminAuditLogs
                .Where(a => a.AdminUserId == targetUserId || (a.TargetType == "User" && a.TargetId == targetIdStr))
                .ToListAsync(cancellationToken);
            foreach (var log in priorAuditLogs)
            {
                if (log.AdminUserId == targetUserId) log.AdminUserId = null;
                if (log.TargetType == "User" && log.TargetId == targetIdStr) log.TargetTitle = null;
            }

            // 4. Remove the user account itself
            dbContext.UserProfiles.Remove(user);

            // 5. Minimal audit record (no deleted user display name or personal data stored)
            dbContext.AdminAuditLogs.Add(new AdminAuditLog
            {
                Id = Guid.NewGuid(),
                AdminUserId = actingAdminId,
                Action = "UserPermanentlyDeleted",
                TargetType = "User",
                TargetId = targetIdStr,
                TargetTitle = null,
                Result = "Succeeded",
                Reason = sanitizedReason,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    operation = OperationHardDelete,
                    totalDeletedRecords = counts.TotalRecords,
                    revokedSessions = revokedSessionCount,
                    detachedSharedReferences = sharedRefs.PublishedLessons + sharedRefs.PublishedProjectRevisions
                        + sharedRefs.UploadedProjectPackages + sharedRefs.ImportHistoryRecords
                        + sharedRefs.ReviewedSuggestions + sharedRefs.AuditLogsAuthored
                }),
                CreatedAtUtc = executedAt
            });

            await dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new DestructiveUserActionResult(
                Succeeded: true,
                StatusCode: StatusCodes.Status200OK,
                ErrorTitle: null,
                ErrorCode: null,
                Operation: OperationHardDelete,
                TargetUserId: targetUserId,
                DeletedCounts: counts,
                DetachedSharedReferences: sharedRefs,
                RevokedSessions: revokedSessionCount,
                ExecutedAtUtc: executedAt);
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

    private static async Task DeletePersonalLearningRecordsAsync(
        OverrideDbContext dbContext,
        Guid targetUserId,
        CancellationToken cancellationToken)
    {
        // Delete independent assessment attempts before versions/assessments to respect Restrict FK
        var indAttempts = await dbContext.IndependentAssessmentAttempts
            .Where(x => x.UserId == targetUserId)
            .ToListAsync(cancellationToken);
        if (indAttempts.Count > 0) dbContext.IndependentAssessmentAttempts.RemoveRange(indAttempts);

        var indAssessments = await dbContext.IndependentAssessments
            .Where(x => x.OwnerUserId == targetUserId)
            .ToListAsync(cancellationToken);
        if (indAssessments.Count > 0)
        {
            var assessmentIds = indAssessments.Select(a => a.Id).ToList();
            var indVersions = await dbContext.IndependentAssessmentVersions
                .Where(v => assessmentIds.Contains(v.AssessmentId))
                .ToListAsync(cancellationToken);
            if (indVersions.Count > 0) dbContext.IndependentAssessmentVersions.RemoveRange(indVersions);
            dbContext.IndependentAssessments.RemoveRange(indAssessments);
        }

        // Knowledge Library progress & activity
        var topicProgress = await dbContext.UserTopicProgress.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (topicProgress.Count > 0) dbContext.UserTopicProgress.RemoveRange(topicProgress);

        var sectionProgress = await dbContext.UserSectionProgress.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (sectionProgress.Count > 0) dbContext.UserSectionProgress.RemoveRange(sectionProgress);

        var lessonAttempts = await dbContext.AssessmentAttempts.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (lessonAttempts.Count > 0) dbContext.AssessmentAttempts.RemoveRange(lessonAttempts);

        var revisions = await dbContext.RevisionSchedules.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (revisions.Count > 0) dbContext.RevisionSchedules.RemoveRange(revisions);

        var bookmarks = await dbContext.Bookmarks.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (bookmarks.Count > 0) dbContext.Bookmarks.RemoveRange(bookmarks);

        var notes = await dbContext.PersonalNotes.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (notes.Count > 0) dbContext.PersonalNotes.RemoveRange(notes);

        var suggestions = await dbContext.TopicSuggestions.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (suggestions.Count > 0) dbContext.TopicSuggestions.RemoveRange(suggestions);

        var activity = await dbContext.UserActivity.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (activity.Count > 0) dbContext.UserActivity.RemoveRange(activity);

        var xp = await dbContext.UserXpTransactions.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (xp.Count > 0) dbContext.UserXpTransactions.RemoveRange(xp);

        var engagement = await dbContext.LearningEngagementDaily.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (engagement.Count > 0) dbContext.LearningEngagementDaily.RemoveRange(engagement);

        var heartbeat = await dbContext.LearningHeartbeatStates.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (heartbeat.Count > 0) dbContext.LearningHeartbeatStates.RemoveRange(heartbeat);

        var roadmaps = await dbContext.UserRoadmaps.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (roadmaps.Count > 0) dbContext.UserRoadmaps.RemoveRange(roadmaps);

        // AI Project Lab personal records
        var projTasks = await dbContext.UserProjectTaskProgress.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (projTasks.Count > 0) dbContext.UserProjectTaskProgress.RemoveRange(projTasks);

        var projEnrollments = await dbContext.UserProjectEnrollments.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (projEnrollments.Count > 0) dbContext.UserProjectEnrollments.RemoveRange(projEnrollments);

        var projBookmarks = await dbContext.ProjectBookmarks.Where(x => x.UserId == targetUserId).ToListAsync(cancellationToken);
        if (projBookmarks.Count > 0) dbContext.ProjectBookmarks.RemoveRange(projBookmarks);
    }

    private static async Task<UserDataImpactCounts> GatherCountsAsync(
        OverrideDbContext dbContext,
        Guid userId,
        bool includeSessions,
        CancellationToken cancellationToken)
    {
        var topicProgress = await dbContext.UserTopicProgress.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var sectionProgress = await dbContext.UserSectionProgress.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var lessonAttempts = await dbContext.AssessmentAttempts.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var revisions = await dbContext.RevisionSchedules.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var bookmarks = await dbContext.Bookmarks.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var projBookmarks = await dbContext.ProjectBookmarks.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var notes = await dbContext.PersonalNotes.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var suggestions = await dbContext.TopicSuggestions.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var activity = await dbContext.UserActivity.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var xp = await dbContext.UserXpTransactions.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var engagement = await dbContext.LearningEngagementDaily.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var heartbeat = await dbContext.LearningHeartbeatStates.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var roadmaps = await dbContext.UserRoadmaps.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var projEnrollments = await dbContext.UserProjectEnrollments.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var projTasks = await dbContext.UserProjectTaskProgress.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var indAssessments = await dbContext.IndependentAssessments.AsNoTracking().CountAsync(x => x.OwnerUserId == userId, cancellationToken);
        var indAttempts = await dbContext.IndependentAssessmentAttempts.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken);
        var sessions = includeSessions
            ? await dbContext.UserSessions.AsNoTracking().CountAsync(x => x.UserId == userId, cancellationToken)
            : 0;

        var total = topicProgress + sectionProgress + lessonAttempts + revisions + bookmarks
            + projBookmarks + notes + suggestions + activity + xp + engagement + heartbeat
            + roadmaps + projEnrollments + projTasks + indAssessments + indAttempts + sessions;

        return new UserDataImpactCounts(
            topicProgress,
            sectionProgress,
            lessonAttempts,
            revisions,
            bookmarks,
            projBookmarks,
            notes,
            suggestions,
            activity,
            xp,
            engagement,
            heartbeat,
            roadmaps,
            projEnrollments,
            projTasks,
            indAssessments,
            indAttempts,
            sessions,
            total);
    }

    private static async Task<SharedReferenceCounts> GatherSharedReferencesAsync(
        OverrideDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var lessons = await dbContext.Lessons.AsNoTracking().CountAsync(l => l.PublishedByUserId == userId, cancellationToken);
        var projectRevisions = await dbContext.ProjectRevisions.AsNoTracking().CountAsync(r => r.PublishedByUserId == userId, cancellationToken);
        var projectPackages = await dbContext.ProjectPackages.AsNoTracking().CountAsync(p => p.UploadedByUserId == userId, cancellationToken);
        var imports = await dbContext.ImportHistory.AsNoTracking().CountAsync(i => i.ImportedByUserId == userId, cancellationToken);
        var reviewedSuggestions = await dbContext.TopicSuggestions.AsNoTracking().CountAsync(s => s.ReviewedByUserId == userId, cancellationToken);
        var auditLogs = await dbContext.AdminAuditLogs.AsNoTracking().CountAsync(a => a.AdminUserId == userId, cancellationToken);

        return new SharedReferenceCounts(lessons, projectRevisions, projectPackages, imports, reviewedSuggestions, auditLogs);
    }

    private static string? ValidateRequest(DestructiveUserActionRequest request, string expectedDisplayName)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return "An administrative reason is required.";
        }

        if (request.Reason.Trim().Length > 500)
        {
            return "Administrative reason must be 500 characters or fewer.";
        }

        if (string.IsNullOrWhiteSpace(request.ConfirmDisplayName) ||
            !string.Equals(request.ConfirmDisplayName.Trim(), expectedDisplayName.Trim(), StringComparison.Ordinal))
        {
            return $"Confirmation name must match \"{expectedDisplayName}\" exactly.";
        }

        return null;
    }

    private static string SanitizeReason(string raw)
    {
        var cleaned = new string(raw.Trim().Where(c => !char.IsControl(c) || c == ' ').ToArray()).Trim();
        return cleaned.Length > 500 ? cleaned[..500] : cleaned;
    }

    private static DestructiveUserActionResult Fail(
        int statusCode,
        string code,
        string title,
        string operation,
        Guid targetUserId) =>
        new(
            Succeeded: false,
            StatusCode: statusCode,
            ErrorTitle: title,
            ErrorCode: code,
            Operation: operation,
            TargetUserId: targetUserId,
            DeletedCounts: new UserDataImpactCounts(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            DetachedSharedReferences: new SharedReferenceCounts(0, 0, 0, 0, 0, 0),
            RevokedSessions: 0,
            ExecutedAtUtc: DateTimeOffset.UtcNow);
}
